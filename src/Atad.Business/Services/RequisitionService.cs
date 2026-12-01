using System.ComponentModel.DataAnnotations;
using Atad.Business.Common;
using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Domain.Rules;
using Atad.Domain.Security;

namespace Atad.Business.Services;

public sealed class RequisitionLineInput
{
    [Range(1, int.MaxValue)] public int ItemId { get; set; }
    [Range(typeof(decimal), "0.001", "100000000", ErrorMessage = "QTY_POSITIVE")] public decimal Quantity { get; set; }
}

public sealed class RequisitionInput
{
    [Range(1, int.MaxValue)] public int RequestingWarehouseId { get; set; }
    /// <summary>Optional; defaults to the requesting warehouse's normal source of supply.</summary>
    public int? SupplyingWarehouseId { get; set; }
    [Range(1, 15)] public int Priority { get; set; } = 13;
    [Required(ErrorMessage = "JUSTIFICATION_REQUIRED"), StringLength(500, MinimumLength = 5, ErrorMessage = "JUSTIFICATION_REQUIRED")] public string Justification { get; set; } = "";
    [MinLength(1, ErrorMessage = "LINES_REQUIRED"), MaxLength(100)] public List<RequisitionLineInput> Lines { get; set; } = new();
}

/// <summary>
/// Requisition cycle through the formation: NEW → SUBMITTED → APPROVED (approver ≠ requester, scope over the requester)
/// → PROCESSED (supplier issues a FEFO-allocated transfer) → COMPLETED (requester receives the transfer).
/// </summary>
public sealed class RequisitionService(
    IRequisitionRepository repo, ICatalogRepository catalog, IUnitOfWork uow,
    ICurrentUser user, IClock clock, ScopeService scope, AuditService audit, DocumentService documents)
{
    public async Task<PagedResult<Requisition>> ListAsync(RequisitionStatus? status, PageRequest page, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        return await repo.ListAsync((await scope.WarehouseIdsAsync(ct)).ToList(), status, page, ct);
    }

    public async Task<Requisition> GetAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var r = await repo.GetAsync(id, ct) ?? throw DomainException.NotFound("requisition");
        var ids = await scope.WarehouseIdsAsync(ct);
        if (!ids.Contains(r.RequestingWarehouseId) && !ids.Contains(r.SupplyingWarehouseId)) throw DomainException.Forbidden("OUT_OF_SCOPE");
        return r;
    }

    public async Task<Requisition> CreateAsync(RequisitionInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.ReqCreate);
        Guard.Valid(input);
        await scope.EnsureWarehouseAsync(input.RequestingWarehouseId, ct);
        var all = await scope.AllWarehousesAsync(ct);
        var reqWh = all.FirstOrDefault(w => w.Id == input.RequestingWarehouseId) ?? throw DomainException.NotFound("warehouse");
        var supplier = input.SupplyingWarehouseId ?? reqWh.SupplierWarehouseId ?? throw new DomainException("NO_SUPPLIER");
        if (supplier == reqWh.Id || all.All(w => w.Id != supplier || !w.Active)) throw new DomainException("NO_SUPPLIER");
        if (input.Lines.GroupBy(l => l.ItemId).Any(g => g.Count() > 1)) throw new DomainException("DUPLICATE_ITEM");

        var seq = await uow.NextSequenceAsync($"REQ-{DocumentRules.Julian(clock.Today)}", ct);
        var r = new Requisition
        {
            Number = DocumentRules.Number("REQ", clock.Today, seq), RequestingWarehouseId = reqWh.Id, SupplyingWarehouseId = supplier,
            Priority = input.Priority, Justification = input.Justification.Trim(), RequestedBy = user.UserName, CreatedAt = clock.UtcNow,
        };
        foreach (var l in input.Lines)
        {
            var item = await catalog.GetAsync(l.ItemId, ct);
            if (item is not { Active: true }) throw DomainException.NotFound("item");
            r.Lines.Add(new RequisitionLine { ItemId = item.Id, Quantity = l.Quantity });
        }
        await repo.AddAsync(r, ct);
        await uow.SaveChangesAsync(ct);
        return r;
    }

    public async Task SubmitAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.ReqCreate);
        var r = await GetAsync(id, ct);
        await scope.EnsureWarehouseAsync(r.RequestingWarehouseId, ct);
        if (r.Status != RequisitionStatus.New) throw DomainException.Conflict("INVALID_STATUS");
        r.Status = RequisitionStatus.Submitted;
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("REQ.SUBMIT", "Requisition", r.Number, ct: ct);
    }

    public async Task DecideAsync(int id, bool approve, string? note, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.ReqApprove);
        var r = await GetAsync(id, ct);
        await scope.EnsureWarehouseAsync(r.RequestingWarehouseId, ct);   // approver must have authority over the requester
        if (r.Status != RequisitionStatus.Submitted) throw DomainException.Conflict("INVALID_STATUS");
        if (r.RequestedBy == user.UserName && user.Role != Roles.Admin) throw DomainException.Forbidden("SOD_SELF_APPROVAL");
        note = Guard.Clean(note, 500);
        if (!approve && note.Length < 3) throw new DomainException("NOTE_REQUIRED");
        r.Status = approve ? RequisitionStatus.Approved : RequisitionStatus.Rejected;
        r.DecidedBy = user.UserName;
        r.DecidedAt = clock.UtcNow;
        r.DecisionNote = note.Length > 0 ? note : null;
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync(approve ? "REQ.APPROVE" : "REQ.REJECT", "Requisition", r.Number, ct: ct);
    }

    public async Task CancelAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.ReqCreate);
        var r = await GetAsync(id, ct);
        await scope.EnsureWarehouseAsync(r.RequestingWarehouseId, ct);
        if (r.Status is not (RequisitionStatus.New or RequisitionStatus.Submitted)) throw DomainException.Conflict("INVALID_STATUS");
        r.Status = RequisitionStatus.Cancelled;
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("REQ.CANCEL", "Requisition", r.Number, ct: ct);
    }

    /// <summary>Supplier fulfils an approved requisition with a FEFO-allocated transfer that is posted immediately (in transit to the requester).</summary>
    public async Task<Document> FulfilAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.ReqFulfill);
        await using var tx = await uow.BeginTransactionAsync(ct);
        var r = await GetAsync(id, ct);
        await scope.EnsureWarehouseAsync(r.SupplyingWarehouseId, ct);
        if (r.Status != RequisitionStatus.Approved) throw DomainException.Conflict("INVALID_STATUS");

        var doc = await documents.CreateTransferAsync(new IssueInput
        {
            WarehouseId = r.SupplyingWarehouseId, ToWarehouseId = r.RequestingWarehouseId, Notes = $"{r.Number}",
            Lines = r.Lines.Select(l => new IssueLineInput { ItemId = l.ItemId, Quantity = l.Quantity - l.IssuedQuantity }).Where(l => l.Quantity > 0).ToList(),
        }, ct);
        doc.RequisitionId = r.Id;
        doc.Dic = "A5A";
        await uow.SaveChangesAsync(ct);
        await documents.PostAsync(doc.Id, ct);   // RequisitionId set → approval already given by the approver
        foreach (var l in r.Lines) l.IssuedQuantity = l.Quantity;
        r.Status = RequisitionStatus.Processed;
        r.FulfilmentDocumentId = doc.Id;
        await uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.LogAsync("REQ.FULFIL", "Requisition", r.Number, $"doc={doc.Number}", ct: ct);
        return doc;
    }
}

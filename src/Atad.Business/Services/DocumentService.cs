using System.ComponentModel.DataAnnotations;
using Atad.Business.Common;
using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Domain.Rules;
using Atad.Domain.Security;

namespace Atad.Business.Services;

public sealed class ReceiptLineInput
{
    [Range(1, int.MaxValue)] public int ItemId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "LOCATION_REQUIRED")] public int LocationId { get; set; }
    [StringLength(40), RegularExpression(@"^[A-Za-z0-9./_-]*$", ErrorMessage = "LOT_FORMAT")] public string? LotNo { get; set; }
    [StringLength(40), RegularExpression(@"^[A-Za-z0-9./_-]*$", ErrorMessage = "SERIAL_FORMAT")] public string? SerialNo { get; set; }
    [Required, RegularExpression(@"^[A-HJ-NP-S]$", ErrorMessage = "CONDITION_FORMAT")] public string Condition { get; set; } = "A";
    [Range(typeof(decimal), "0.001", "100000000", ErrorMessage = "QTY_POSITIVE")] public decimal Quantity { get; set; }
    public DateOnly? Expiry { get; set; }
    public DateOnly? ManufacturedOn { get; set; }
}

public sealed class ReceiptInput
{
    [Range(1, int.MaxValue)] public int WarehouseId { get; set; }
    [StringLength(40)] public string? PurchaseOrderNo { get; set; }
    public bool NotDueIn { get; set; }
    [StringLength(60)] public string? Reference { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
    [MinLength(1, ErrorMessage = "LINES_REQUIRED"), MaxLength(200)] public List<ReceiptLineInput> Lines { get; set; } = new();
}

public sealed class IssueLineInput
{
    [Range(1, int.MaxValue)] public int ItemId { get; set; }
    [Range(typeof(decimal), "0.001", "100000000", ErrorMessage = "QTY_POSITIVE")] public decimal Quantity { get; set; }
    /// <summary>Optional explicit stock line; when empty the system allocates FEFO.</summary>
    public int? BalanceId { get; set; }
}

public sealed class IssueInput
{
    [Range(1, int.MaxValue)] public int WarehouseId { get; set; }
    /// <summary>Transfer destination (TRANSFER only).</summary>
    public int? ToWarehouseId { get; set; }
    /// <summary>Receiving unit code (ISSUE only), e.g. CO-111.</summary>
    [StringLength(30)] public string? IssuedToUnitCode { get; set; }
    [StringLength(500)] public string? Notes { get; set; }
    /// <summary>Required when an explicit lot bypasses an older serviceable lot (FEFO override).</summary>
    [StringLength(300)] public string? FefoReason { get; set; }
    [MinLength(1, ErrorMessage = "LINES_REQUIRED"), MaxLength(200)] public List<IssueLineInput> Lines { get; set; } = new();
}

public sealed class AdjustLineInput
{
    [Range(1, int.MaxValue)] public int ItemId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "LOCATION_REQUIRED")] public int LocationId { get; set; }
    [StringLength(40)] public string? LotNo { get; set; }
    [StringLength(40)] public string? SerialNo { get; set; }
    [Required, RegularExpression(@"^[A-HJ-NP-S]$")] public string Condition { get; set; } = "A";
    [Range(typeof(decimal), "-100000000", "100000000")] public decimal Delta { get; set; }
    public DateOnly? Expiry { get; set; }
}

public sealed class AdjustInput
{
    [Range(1, int.MaxValue)] public int WarehouseId { get; set; }
    [Required(ErrorMessage = "REASON_REQUIRED"), StringLength(500, MinimumLength = 5, ErrorMessage = "REASON_REQUIRED")] public string Notes { get; set; } = "";
    [MinLength(1, ErrorMessage = "LINES_REQUIRED"), MaxLength(200)] public List<AdjustLineInput> Lines { get; set; } = new();
}

public sealed record LotOption(StockBalance Balance, DateOnly? EffectiveExpiry, bool Issuable, string? BlockCode, int FefoRank);

/// <summary>
/// Stock documents: create (draft) → post. Enforces location, lot/serial control, explosive limits,
/// issuable condition, expired-stock block, FEFO, non-negative stock, scope and separation of duties.
/// </summary>
public sealed class DocumentService(
    IDocumentRepository docs, IStockRepository stock, ICatalogRepository catalog, IOrganizationRepository org,
    IAssetRepository assets, IRequisitionRepository requisitions, IUnitOfWork uow, ICurrentUser user, IClock clock,
    ScopeService scope, AuditService audit, AttachmentService attachments)
{
    // ───────────── queries ─────────────
    public async Task<PagedResult<Document>> ListAsync(DocumentType? type, PageRequest page, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        return await docs.ListAsync((await scope.WarehouseIdsAsync(ct)).ToList(), type, page, ct);
    }

    public async Task<Document> GetAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var d = await docs.GetAsync(id, ct) ?? throw DomainException.NotFound("document");
        var ids = await scope.WarehouseIdsAsync(ct);
        if (!ids.Contains(d.WarehouseId) && !(d.ToWarehouseId is { } t && ids.Contains(t))) throw DomainException.Forbidden("OUT_OF_SCOPE");
        return d;
    }

    public Task<List<ReceiptCertificate>> CertificatesAsync(int documentId, CancellationToken ct = default) => docs.CertificatesAsync(documentId, ct);

    public async Task<PagedResult<StockBalance>> StockAsync(int? warehouseId, string? text, PageRequest page, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        if (warehouseId is { } w) await scope.EnsureWarehouseAsync(w, ct);
        return await stock.SearchAsync(new StockQuery((await scope.WarehouseIdsAsync(ct)).ToList(), warehouseId, null, text, false, page), ct);
    }

    /// <summary>Lots of an item in a warehouse in FEFO order, with the reason a lot is not issuable.</summary>
    public async Task<List<LotOption>> LotOptionsAsync(int warehouseId, int itemId, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        await scope.EnsureWarehouseAsync(warehouseId, ct);
        var item = await catalog.GetAsync(itemId, ct) ?? throw DomainException.NotFound("item");
        return Rank(item, await stock.LotsAsync(warehouseId, itemId, ct));
    }

    private List<LotOption> Rank(Item item, IEnumerable<StockBalance> lots)
    {
        var today = clock.Today;
        var typeII = ShelfLifeRules.IsTypeII(item.ShelfLifeCode);
        var opts = lots.Where(b => b.Quantity > 0).Select(b =>
        {
            var exp = ShelfLifeRules.EffectiveExpiry(b.Expiry, b.ManufacturedOn, item.ShelfLifeMonths);
            string? block = !DocumentRules.IsIssuable(b.Condition) ? "CONDITION_NOT_ISSUABLE"
                          : ShelfLifeRules.BlocksIssue(item, exp, today) ? "STOCK_EXPIRED" : null;
            return (b, exp, block);
        });
        // FEFO: Type II shelf-life → oldest manufacture date first; otherwise earliest expiry first.
        var ordered = typeII
            ? opts.OrderBy(x => x.b.ManufacturedOn ?? DateOnly.MaxValue).ThenBy(x => x.exp ?? DateOnly.MaxValue).ThenBy(x => x.b.Id)
            : opts.OrderBy(x => x.exp ?? DateOnly.MaxValue).ThenBy(x => x.b.ManufacturedOn ?? DateOnly.MaxValue).ThenBy(x => x.b.Id);
        return ordered.Select((x, i) => new LotOption(x.b, x.exp, x.block is null, x.block, i + 1)).ToList();
    }

    // ───────────── receipt ─────────────
    public async Task<Document> CreateReceiptAsync(ReceiptInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.DocCreate);
        Guard.Valid(input);
        await scope.EnsureWarehouseAsync(input.WarehouseId, ct);
        var doc = await NewDocAsync(DocumentType.Receipt, input.WarehouseId, ct);
        doc.PurchaseOrderNo = NullIfEmpty(input.PurchaseOrderNo);
        doc.NotDueIn = input.NotDueIn;
        doc.Dic = DocumentRules.ReceiptDic(doc.PurchaseOrderNo is not null, false, input.NotDueIn);
        doc.Reference = NullIfEmpty(input.Reference);
        doc.Notes = NullIfEmpty(input.Notes);
        var serials = new HashSet<string>();
        foreach (var l in input.Lines)
        {
            var item = await ActiveItem(l.ItemId, ct);
            await LocationOf(input.WarehouseId, l.LocationId, ct);
            var lot = (l.LotNo ?? "").Trim();
            var serial = (l.SerialNo ?? "").Trim();
            if (item.LotControlled && lot.Length == 0) throw new DomainException("LOT_REQUIRED");
            if (item.SerialControlled)
            {
                if (serial.Length == 0) throw new DomainException("SERIAL_REQUIRED");
                if (l.Quantity != 1) throw new DomainException("SERIAL_QTY_ONE");
                if (!serials.Add($"{item.Id}|{serial}")) throw new DomainException("SERIAL_DUPLICATE");
            }
            if (ShelfLifeRules.IsShelfLife(item) && !item.IsAmmunition && l.Expiry is null && l.ManufacturedOn is null)
                throw new DomainException("SL_DATE_REQUIRED");
            if (l.ManufacturedOn > clock.Today) throw new DomainException("SL_MFG_FUTURE");
            if (l.Expiry is { } e && l.ManufacturedOn is { } m && e <= m) throw new DomainException("EXPIRY_BEFORE_MFG");
            doc.Lines.Add(new DocumentLine
            {
                ItemId = item.Id, LocationId = l.LocationId, LotNo = lot, SerialNo = serial, Condition = l.Condition, Quantity = l.Quantity,
                ManufacturedOn = l.ManufacturedOn, Expiry = ShelfLifeRules.EffectiveExpiry(l.Expiry, l.ManufacturedOn, item.ShelfLifeMonths),
            });
        }
        await docs.AddAsync(doc, ct);
        await uow.SaveChangesAsync(ct);
        return doc;
    }

    // ───────────── issue / transfer ─────────────
    public Task<Document> CreateIssueAsync(IssueInput input, CancellationToken ct = default) => CreateOutboundAsync(DocumentType.Issue, input, ct);
    public Task<Document> CreateTransferAsync(IssueInput input, CancellationToken ct = default) => CreateOutboundAsync(DocumentType.Transfer, input, ct);

    private async Task<Document> CreateOutboundAsync(DocumentType type, IssueInput input, CancellationToken ct)
    {
        Guard.Require(user, Permissions.DocCreate);
        Guard.Valid(input);
        await scope.EnsureWarehouseAsync(input.WarehouseId, ct);
        var doc = await NewDocAsync(type, input.WarehouseId, ct);
        doc.Dic = DocumentRules.Dic(type);
        doc.Notes = NullIfEmpty(input.Notes);
        if (type == DocumentType.Transfer)
        {
            if (input.ToWarehouseId is not { } to || to == input.WarehouseId) throw new DomainException("TRANSFER_DESTINATION_REQUIRED");
            if ((await scope.AllWarehousesAsync(ct)).All(w => w.Id != to || !w.Active)) throw DomainException.NotFound("warehouse");
            doc.ToWarehouseId = to;
        }
        else
        {
            var code = (input.IssuedToUnitCode ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) throw new DomainException("ISSUE_TO_UNIT_REQUIRED");
            if ((await scope.AllUnitsAsync(ct)).All(u => u.Code != code)) throw new DomainException("UNKNOWN_UNIT");
            doc.Reference = code;
        }
        if (!string.IsNullOrWhiteSpace(input.FefoReason)) doc.Notes = Guard.Clean($"FEFO: {input.FefoReason.Trim()} | {doc.Notes}", 500);

        foreach (var l in input.Lines)
        {
            var item = await ActiveItem(l.ItemId, ct);
            var ranked = Rank(item, await stock.LotsAsync(input.WarehouseId, item.Id, ct));
            if (l.BalanceId is { } bid)
            {
                var opt = ranked.FirstOrDefault(o => o.Balance.Id == bid) ?? throw DomainException.NotFound("stock line");
                if (opt.BlockCode is { } block) throw new DomainException(block, block == "STOCK_EXPIRED" ? ErrorKind.Conflict : ErrorKind.Validation);
                if (opt.Balance.Quantity < l.Quantity) throw DomainException.Conflict("INSUFFICIENT_QTY");
                var older = ranked.Any(o => o.Issuable && o.FefoRank < opt.FefoRank && o.Balance.LotNo != opt.Balance.LotNo);
                if (older && string.IsNullOrWhiteSpace(input.FefoReason)) throw DomainException.Conflict("FEFO_OLDER_LOT");
                doc.Lines.Add(LineFrom(opt.Balance, l.Quantity));
            }
            else
            {
                if (ranked.Where(o => o.Issuable).Sum(o => o.Balance.Quantity) < l.Quantity)
                    throw DomainException.Conflict(ranked.Any(o => o.BlockCode == "STOCK_EXPIRED") ? "STOCK_EXPIRED" : "INSUFFICIENT_QTY");
                doc.Lines.Add(new DocumentLine { ItemId = item.Id, Quantity = l.Quantity, Condition = "" }); // allocated FEFO at posting
            }
        }
        await docs.AddAsync(doc, ct);
        await uow.SaveChangesAsync(ct);
        return doc;
    }

    // ───────────── adjust ─────────────
    public async Task<Document> CreateAdjustAsync(AdjustInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.DocCreate);
        Guard.Valid(input);
        await scope.EnsureWarehouseAsync(input.WarehouseId, ct);
        if (input.Lines.Any(l => l.Delta == 0)) throw new DomainException("QTY_NONZERO");
        var doc = await NewDocAsync(DocumentType.Adjust, input.WarehouseId, ct);
        doc.Notes = input.Notes.Trim();
        doc.Dic = DocumentRules.Dic(DocumentType.Adjust, input.Lines.Sum(l => l.Delta));
        foreach (var l in input.Lines)
        {
            await ActiveItem(l.ItemId, ct);
            await LocationOf(input.WarehouseId, l.LocationId, ct);
            doc.Lines.Add(new DocumentLine
            {
                ItemId = l.ItemId, LocationId = l.LocationId, LotNo = (l.LotNo ?? "").Trim(), SerialNo = (l.SerialNo ?? "").Trim(),
                Condition = l.Condition, Quantity = l.Delta, Expiry = l.Expiry,
            });
        }
        await docs.AddAsync(doc, ct);
        await uow.SaveChangesAsync(ct);
        return doc;
    }

    // ───────────── posting ─────────────
    public async Task<Document> PostAsync(int id, CancellationToken ct = default)
    {
        await using var tx = await uow.BeginTransactionAsync(ct);
        var doc = await docs.GetAsync(id, ct) ?? throw DomainException.NotFound("document");
        if (doc.Status != DocumentStatus.Draft) throw DomainException.Conflict("NOT_DRAFT");
        await scope.EnsureWarehouseAsync(doc.WarehouseId, ct);

        if (doc.Type == DocumentType.Receipt) Guard.Require(user, Permissions.Receive);
        else
        {
            Guard.Require(user, Permissions.Approve);
            // Separation of duties: the creator cannot post their own outbound/adjustment document (ADMIN excepted).
            if (doc.CreatedBy == user.UserName && user.Role != Roles.Admin && doc.RequisitionId is null) throw DomainException.Forbidden("SOD_SELF_APPROVAL");
        }

        switch (doc.Type)
        {
            case DocumentType.Receipt: await ApplyReceiptAsync(doc, doc.WarehouseId, null, ct); doc.Status = DocumentStatus.Posted; break;
            case DocumentType.Issue: await ApplyOutboundAsync(doc, ct); doc.Status = DocumentStatus.Posted; break;
            case DocumentType.Transfer: await ApplyOutboundAsync(doc, ct); doc.Status = DocumentStatus.InTransit; break;
            case DocumentType.Adjust: await ApplyAdjustAsync(doc, ct); doc.Status = DocumentStatus.Posted; break;
            default: throw new DomainException("UNSUPPORTED_TYPE");
        }
        doc.PostedBy = user.UserName;
        doc.PostedAt = clock.UtcNow;
        await uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.LogAsync("DOC.POST", "Document", doc.Number, $"type={doc.Type};dic={doc.Dic};lines={doc.Lines.Count}", ct: ct);
        return doc;
    }

    /// <summary>Receives an in-transit transfer at the destination into one location.</summary>
    public async Task<Document> ReceiveTransferAsync(int id, int locationId, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.Receive);
        await using var tx = await uow.BeginTransactionAsync(ct);
        var doc = await docs.GetAsync(id, ct) ?? throw DomainException.NotFound("document");
        if (doc.Type != DocumentType.Transfer || doc.Status != DocumentStatus.InTransit) throw DomainException.Conflict("NOT_IN_TRANSIT");
        await scope.EnsureWarehouseAsync(doc.ToWarehouseId!.Value, ct);
        await ApplyReceiptAsync(doc, doc.ToWarehouseId.Value, locationId, ct);
        doc.Status = DocumentStatus.Received;
        doc.ReceivedBy = user.UserName;
        doc.ReceivedAt = clock.UtcNow;
        if (doc.RequisitionId is { } rid && await requisitions.GetAsync(rid, ct) is { } req && req.Status == RequisitionStatus.Processed)
            req.Status = RequisitionStatus.Completed;
        await uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.LogAsync("DOC.RECEIVE", "Document", doc.Number, null, ct: ct);
        return doc;
    }

    /// <summary>Certificate of conformance / fitness attached to a receipt line (item + lot/serial).</summary>
    public async Task<ReceiptCertificate> AddCertificateAsync(int documentId, int lineId, string certificateNo, string? issuer, FileUpload file, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.DocCreate);
        var doc = await GetAsync(documentId, ct);
        if (doc.Type != DocumentType.Receipt) throw new DomainException("CERT_RECEIPT_ONLY");
        await scope.EnsureWarehouseAsync(doc.WarehouseId, ct);
        var line = doc.Lines.FirstOrDefault(l => l.Id == lineId) ?? throw DomainException.NotFound("line");
        certificateNo = Guard.Clean(certificateNo, 60);
        if (certificateNo.Length < 2) throw new DomainException("CERT_NO_REQUIRED");
        var a = await attachments.SaveAsync(AttachmentOwner.Document, doc.Id, AttachmentKind.ReceiptCertificate, file, ct);
        var cert = new ReceiptCertificate
        {
            DocumentId = doc.Id, ItemId = line.ItemId, LotNo = line.LotNo, SerialNo = line.SerialNo,
            CertificateNo = certificateNo, Issuer = NullIfEmpty(Guard.Clean(issuer, 120)), AttachmentId = a.Id,
        };
        await docs.AddAsync(cert, ct);
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("DOC.CERT", "Document", doc.Number, $"cert={certificateNo}", ct: ct);
        return cert;
    }

    // ───────────── internals ─────────────
    private async Task ApplyReceiptAsync(Document doc, int warehouseId, int? overrideLocation, CancellationToken ct)
    {
        foreach (var l in doc.Lines)
        {
            var item = await ActiveItem(l.ItemId, ct);
            var locationId = overrideLocation ?? l.LocationId ?? throw new DomainException("LOCATION_REQUIRED");
            var loc = await LocationOf(warehouseId, locationId, ct);
            await CheckExplosiveLimitsAsync(item, loc, l.Quantity, ct);
            if (item.SerialControlled && await stock.SerialOnHandAsync(item.Id, l.SerialNo, ct)) throw DomainException.Conflict("SERIAL_DUPLICATE");

            var bal = await stock.FindAsync(warehouseId, loc.Id, item.Id, l.LotNo, l.SerialNo, l.Condition, ct);
            if (bal is null)
            {
                await stock.AddAsync(new StockBalance
                {
                    WarehouseId = warehouseId, LocationId = loc.Id, ItemId = item.Id, LotNo = l.LotNo, SerialNo = l.SerialNo,
                    Condition = l.Condition, Quantity = l.Quantity, Expiry = l.Expiry, ManufacturedOn = l.ManufacturedOn,
                }, ct);
            }
            else
            {
                bal.Quantity += l.Quantity;
                bal.Expiry ??= l.Expiry;
                bal.ManufacturedOn ??= l.ManufacturedOn;
                bal.ConcurrencyStamp = Guid.NewGuid();
            }
            if (overrideLocation is not null) l.ToLocationId = loc.Id;

            if (item.SerialControlled)
            {
                var asset = await assets.FindBySerialAsync(item.Id, l.SerialNo, ct);
                if (asset is null)
                {
                    var seq = await uow.NextSequenceAsync($"AST-{DocumentRules.Julian(clock.Today)}", ct);
                    await assets.AddAsync(new Asset
                    {
                        AssetNo = DocumentRules.Number("AST", clock.Today, seq), ItemId = item.Id, SerialNo = l.SerialNo,
                        WarehouseId = warehouseId, LocationId = loc.Id, Status = "IN_STOCK", Condition = l.Condition,
                    }, ct);
                }
                else { asset.WarehouseId = warehouseId; asset.LocationId = loc.Id; asset.Status = "IN_STOCK"; asset.HolderUnitId = null; asset.Condition = l.Condition; }
            }
            await uow.SaveChangesAsync(ct);   // flush per line so later lines see the new balance
        }
    }

    private async Task ApplyOutboundAsync(Document doc, CancellationToken ct)
    {
        int? holder = null;
        if (doc.Type == DocumentType.Issue && doc.Reference is { } code)
            holder = (await scope.AllUnitsAsync(ct)).FirstOrDefault(u => u.Code == code)?.Id;

        foreach (var l in doc.Lines.ToList())
        {
            var item = await ActiveItem(l.ItemId, ct);
            var ranked = Rank(item, await stock.LotsAsync(doc.WarehouseId, item.Id, ct));
            var allocations = new List<(StockBalance Bal, decimal Qty)>();
            if (l.LocationId is { } locId)
            {
                var opt = ranked.FirstOrDefault(o => o.Balance.LocationId == locId && o.Balance.LotNo == l.LotNo && o.Balance.SerialNo == l.SerialNo && o.Balance.Condition == l.Condition)
                          ?? throw DomainException.Conflict("INSUFFICIENT_QTY");
                if (opt.BlockCode is { } block) throw new DomainException(block, block == "STOCK_EXPIRED" ? ErrorKind.Conflict : ErrorKind.Validation);
                if (opt.Balance.Quantity < l.Quantity) throw DomainException.Conflict("INSUFFICIENT_QTY");
                allocations.Add((opt.Balance, l.Quantity));
            }
            else
            {
                var need = l.Quantity;
                foreach (var o in ranked.Where(o => o.Issuable))
                {
                    if (need <= 0) break;
                    var take = Math.Min(need, o.Balance.Quantity);
                    allocations.Add((o.Balance, take));
                    need -= take;
                }
                if (need > 0) throw DomainException.Conflict(ranked.Any(o => o.BlockCode == "STOCK_EXPIRED") ? "STOCK_EXPIRED" : "INSUFFICIENT_QTY");
                doc.Lines.Remove(l);   // replace the unallocated line by the actual lots (traceability)
                foreach (var (bal, qty) in allocations) doc.Lines.Add(LineFrom(bal, qty));
            }
            foreach (var (bal, qty) in allocations)
            {
                bal.Quantity -= qty;
                bal.ConcurrencyStamp = Guid.NewGuid();
                if (item.SerialControlled && await assets.FindBySerialAsync(item.Id, bal.SerialNo, ct) is { } asset)
                {
                    asset.Status = doc.Type == DocumentType.Issue ? "ISSUED" : "IN_TRANSIT";
                    asset.HolderUnitId = holder;
                    asset.LocationId = null;
                }
            }
            await uow.SaveChangesAsync(ct);
        }
    }

    private async Task ApplyAdjustAsync(Document doc, CancellationToken ct)
    {
        foreach (var l in doc.Lines)
        {
            var item = await ActiveItem(l.ItemId, ct);
            var loc = await LocationOf(doc.WarehouseId, l.LocationId ?? 0, ct);
            var bal = await stock.FindAsync(doc.WarehouseId, loc.Id, item.Id, l.LotNo, l.SerialNo, l.Condition, ct);
            if (l.Quantity < 0)
            {
                if (bal is null || bal.Quantity + l.Quantity < 0) throw DomainException.Conflict("NEGATIVE_STOCK");
                bal.Quantity += l.Quantity;
                bal.ConcurrencyStamp = Guid.NewGuid();
            }
            else
            {
                await CheckExplosiveLimitsAsync(item, loc, l.Quantity, ct);
                if (bal is null)
                    await stock.AddAsync(new StockBalance
                    {
                        WarehouseId = doc.WarehouseId, LocationId = loc.Id, ItemId = item.Id, LotNo = l.LotNo, SerialNo = l.SerialNo,
                        Condition = l.Condition, Quantity = l.Quantity, Expiry = l.Expiry,
                    }, ct);
                else { bal.Quantity += l.Quantity; bal.ConcurrencyStamp = Guid.NewGuid(); }
            }
            await uow.SaveChangesAsync(ct);
        }
    }

    /// <summary>Ammunition storage: hazard division must be allowed in the location and net explosive weight must not exceed the limit.</summary>
    private async Task CheckExplosiveLimitsAsync(Item item, Location loc, decimal qty, CancellationToken ct)
    {
        if (!item.IsAmmunition) return;
        if (!string.IsNullOrWhiteSpace(loc.AllowedHazardDivisions) && item.HazardDivision is { } hd
            && !loc.AllowedHazardDivisions.Split(',', StringSplitOptions.TrimEntries).Contains(hd))
            throw DomainException.Conflict("HD_NOT_ALLOWED");
        if (loc.MaxNetExplosiveKg is { } max && item.NetExplosiveKg is { } kg)
        {
            var current = (await stock.InLocationAsync(loc.Id, ct)).Sum(b => (double)b.Quantity * (b.Item?.NetExplosiveKg ?? 0));
            if (current + (double)qty * kg > max + 1e-9) throw DomainException.Conflict("NEW_LIMIT_EXCEEDED");
        }
    }

    private static DocumentLine LineFrom(StockBalance b, decimal qty) => new()
    {
        ItemId = b.ItemId, LocationId = b.LocationId, LotNo = b.LotNo, SerialNo = b.SerialNo, Condition = b.Condition,
        Quantity = qty, Expiry = b.Expiry, ManufacturedOn = b.ManufacturedOn,
    };

    internal async Task<Document> NewDocAsync(DocumentType type, int warehouseId, CancellationToken ct)
    {
        var prefix = DocumentRules.Prefix(type);
        var seq = await uow.NextSequenceAsync($"{prefix}-{DocumentRules.Julian(clock.Today)}", ct);
        return new Document
        {
            Number = DocumentRules.Number(prefix, clock.Today, seq), Type = type, Status = DocumentStatus.Draft,
            WarehouseId = warehouseId, CreatedBy = user.UserName, CreatedAt = clock.UtcNow,
        };
    }

    private async Task<Item> ActiveItem(int id, CancellationToken ct)
    {
        var item = await catalog.GetAsync(id, ct);
        return item is { Active: true } ? item : throw DomainException.NotFound("item");
    }

    private async Task<Location> LocationOf(int warehouseId, int locationId, CancellationToken ct)
    {
        var loc = await org.LocationAsync(locationId, ct) ?? throw new DomainException("LOCATION_REQUIRED");
        if (loc.WarehouseId != warehouseId || !loc.Active) throw new DomainException("LOCATION_WRONG_WAREHOUSE");
        return loc;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

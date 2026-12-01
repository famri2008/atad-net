using Atad.Business.Common;
using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Domain.Rules;
using Atad.Domain.Security;
using Microsoft.Extensions.Options;

namespace Atad.Business.Services;

public sealed record ShelfLifeRow(
    StockBalance Balance, string SlType, DateOnly? EffectiveExpiry, int? DaysLeft, ShelfLifeStatus Status, StatusBand Band,
    string RecommendedCondition, bool ExtensionEligible);

public sealed record BandSummary(int Red, int Orange, int Green, int Gray);

/// <summary>Shelf-life search with colour bands and Type II lot extension (request → inspection → decision with certificate).</summary>
public sealed class ShelfLifeService(
    IStockRepository stock, ICatalogRepository catalog, ILotExtensionRepository extensions, IAttachmentRepository files,
    IUnitOfWork uow, ICurrentUser user, IClock clock, ScopeService scope, AuditService audit, AttachmentService attachments,
    IOptions<AtadOptions> options)
{
    public async Task<(List<ShelfLifeRow> Rows, BandSummary Summary)> SearchAsync(int? warehouseId, string? text, StatusBand? band, int? withinDays, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        if (warehouseId is { } w) await scope.EnsureWarehouseAsync(w, ct);
        var within = Math.Clamp(withinDays ?? options.Value.ShelfLifeNearDays, 1, 3650);
        var codes = (await catalog.ShelfLifeCodesAsync(ct)).ToDictionary(c => c.Code, c => c.Type);
        var pending = (await extensions.ListAsync((await scope.WarehouseIdsAsync(ct)).ToList(), null, ct))
            .Where(e => e.Status is ApprovalStatus.Pending or ApprovalStatus.Inspected)
            .Select(e => (e.WarehouseId, e.ItemId, e.LotNo)).ToHashSet();
        var today = clock.Today;
        var rows = (await stock.ShelfLifeCandidatesAsync((await scope.WarehouseIdsAsync(ct)).ToList(), warehouseId, text, ct)).Select(b =>
        {
            var item = b.Item!;
            var type = codes.GetValueOrDefault(item.ShelfLifeCode ?? "0", ShelfLifeRules.IsTypeII(item.ShelfLifeCode) ? "II" : "I");
            var exp = ShelfLifeRules.EffectiveExpiry(b.Expiry, b.ManufacturedOn, item.ShelfLifeMonths);
            int? days = exp is { } e ? e.DayNumber - today.DayNumber : null;
            var status = ShelfLifeRules.Status(days, type == "II", within);
            var eligible = type == "II" && !b.Opened && b.LotNo.Length > 0 && exp is not null && !pending.Contains((b.WarehouseId, b.ItemId, b.LotNo));
            return new ShelfLifeRow(b, type, exp, days, status, ShelfLifeRules.Band(status),
                ShelfLifeRules.RecommendedCondition(days, type == "II", options.Value.ConditionBDays, options.Value.ConditionCDays), eligible);
        }).ToList();
        var summary = new BandSummary(rows.Count(r => r.Band == StatusBand.Red), rows.Count(r => r.Band == StatusBand.Orange),
                                      rows.Count(r => r.Band == StatusBand.Green), rows.Count(r => r.Band == StatusBand.Gray));
        if (band is { } bf) rows = rows.Where(r => r.Band == bf).ToList();
        return (rows.OrderBy(r => r.DaysLeft ?? int.MaxValue).ThenBy(r => r.Balance.Item!.Niin).Take(2000).ToList(), summary);
    }

    public async Task<List<LotExtension>> ExtensionsAsync(ApprovalStatus? status, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        return await extensions.ListAsync((await scope.WarehouseIdsAsync(ct)).ToList(), status, ct);
    }

    public async Task<LotExtension> GetExtensionAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var e = await extensions.GetAsync(id, ct) ?? throw DomainException.NotFound("extension");
        await scope.EnsureWarehouseAsync(e.WarehouseId, ct);
        return e;
    }

    /// <summary>Marks a package/lot as opened — opened packages can no longer be extended.</summary>
    public async Task MarkOpenedAsync(int balanceId, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.AssetManage);
        var b = await stock.GetAsync(balanceId, ct) ?? throw DomainException.NotFound("stock line");
        await scope.EnsureWarehouseAsync(b.WarehouseId, ct);
        if (b.Opened) throw DomainException.Conflict("SL_ALREADY_OPENED");
        b.Opened = true;
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("SL.OPENED", "StockBalance", b.Id.ToString(), $"lot={b.LotNo}", ct: ct);
    }

    public async Task<LotExtension> RequestExtensionAsync(int balanceId, DateOnly newExpiry, string reason, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.AssetManage);
        var b = await stock.GetAsync(balanceId, ct) ?? throw DomainException.NotFound("stock line");
        await scope.EnsureWarehouseAsync(b.WarehouseId, ct);
        var item = b.Item!;
        if (item.IsAmmunition) throw new DomainException("SL_AMMO_EXCLUDED");
        if (!ShelfLifeRules.IsTypeII(item.ShelfLifeCode)) throw DomainException.Conflict("SL_NON_EXTENDABLE");
        if (b.LotNo.Length == 0) throw new DomainException("LOT_REQUIRED");
        var lot = await stock.ByLotAsync(b.WarehouseId, b.ItemId, b.LotNo, ct);
        if (lot.Any(x => x.Opened)) throw DomainException.Conflict("SL_OPENED");
        var old = ShelfLifeRules.EffectiveExpiry(b.Expiry, b.ManufacturedOn, item.ShelfLifeMonths) ?? throw new DomainException("SL_DATE_REQUIRED");
        if (newExpiry <= old || newExpiry <= clock.Today) throw new DomainException("EXTENSION_DATE");
        reason = Guard.Clean(reason, 500);
        if (reason.Length < 5) throw new DomainException("REASON_REQUIRED");
        if (await extensions.HasPendingAsync(b.WarehouseId, b.ItemId, b.LotNo, ct)) throw DomainException.Conflict("EXTENSION_PENDING");
        var e = new LotExtension
        {
            ItemId = b.ItemId, WarehouseId = b.WarehouseId, LotNo = b.LotNo, OldExpiry = old, NewExpiry = newExpiry,
            Reason = reason, RequestedBy = user.UserName, RequestedAt = clock.UtcNow,
        };
        await extensions.AddAsync(e, ct);
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("SL.EXT.REQUEST", "LotExtension", e.Id.ToString(), $"lot={b.LotNo};new={newExpiry:yyyy-MM-dd}", ct: ct);
        return e;
    }

    public async Task InspectAsync(int id, bool pass, string note, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.Receive);
        var e = await GetExtensionAsync(id, ct);
        if (e.Status != ApprovalStatus.Pending) throw DomainException.Conflict("INVALID_STATUS");
        note = Guard.Clean(note, 500);
        if (note.Length < 3) throw new DomainException("NOTE_REQUIRED");
        e.Status = ApprovalStatus.Inspected;
        e.InspectionResult = pass ? CalibrationResult.Pass : CalibrationResult.Fail;
        e.InspectionNote = note; e.InspectedBy = user.UserName; e.InspectedAt = clock.UtcNow;
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("SL.EXT.INSPECT", "LotExtension", e.Id.ToString(), pass ? "PASS" : "FAIL", ct: ct);
    }

    public async Task<Attachment> UploadCertificateAsync(int id, FileUpload file, CancellationToken ct = default)
    {
        if (!user.Has(Permissions.AssetManage) && !user.Has(Permissions.Approve)) throw DomainException.Forbidden("PERMISSION_DENIED");
        var e = await GetExtensionAsync(id, ct);
        if (e.Status is ApprovalStatus.Approved or ApprovalStatus.Rejected) throw DomainException.Conflict("INVALID_STATUS");
        var a = await attachments.SaveAsync(AttachmentOwner.LotExtension, e.Id, AttachmentKind.ExtensionCertificate, file, ct);
        await audit.LogAsync("SL.EXT.CERT", "LotExtension", e.Id.ToString(), a.Sha256[..12], ct: ct);
        return a;
    }

    public async Task DecideAsync(int id, bool approve, string note, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.Approve);
        await using var tx = await uow.BeginTransactionAsync(ct);
        var e = await GetExtensionAsync(id, ct);
        if (e.Status != ApprovalStatus.Inspected) throw DomainException.Conflict("INSPECTION_REQUIRED");
        if (e.RequestedBy == user.UserName && user.Role != Roles.Admin) throw DomainException.Forbidden("SOD_SELF_APPROVAL");
        note = Guard.Clean(note, 500);
        if (note.Length < 3) throw new DomainException("NOTE_REQUIRED");
        if (approve)
        {
            if (e.InspectionResult != CalibrationResult.Pass || e.NewExpiry <= clock.Today) throw DomainException.Conflict("INSPECTION_REQUIRED");
            if (!await files.AnyAsync(AttachmentOwner.LotExtension, e.Id, AttachmentKind.ExtensionCertificate, ct)) throw DomainException.Conflict("EXT_CERT_REQUIRED");
            var lot = await stock.ByLotAsync(e.WarehouseId, e.ItemId, e.LotNo, ct);
            var item = e.Item!;
            if (lot.Count == 0 || lot.Any(b => ShelfLifeRules.EffectiveExpiry(b.Expiry, b.ManufacturedOn, item.ShelfLifeMonths) != e.OldExpiry)) throw DomainException.Conflict("LOT_CHANGED");
            if (lot.Any(b => b.Opened)) throw DomainException.Conflict("SL_OPENED");
            var days = e.NewExpiry.DayNumber - clock.Today.DayNumber;
            foreach (var b in lot)
            {
                b.Expiry = e.NewExpiry;
                if (b.Condition is "J" or "H") b.Condition = ShelfLifeRules.RecommendedCondition(days, true, options.Value.ConditionBDays, options.Value.ConditionCDays);
                b.ConcurrencyStamp = Guid.NewGuid();
            }
        }
        e.Status = approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        e.DecidedBy = user.UserName; e.DecidedAt = clock.UtcNow; e.DecisionNote = note;
        await uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.LogAsync(approve ? "SL.EXT.APPROVE" : "SL.EXT.REJECT", "LotExtension", e.Id.ToString(), $"lot={e.LotNo}", ct: ct);
    }
}

public sealed record CalibrationRow(AssetCalibrationRow Source, CalibrationStatus Status, StatusBand Band, int? DaysLeft);

/// <summary>Calibration tracking for calibration-required items (status colours, records, extensions with certificate and separation of duties).</summary>
public sealed class CalibrationService(
    IAssetRepository assets, IAttachmentRepository files, IUnitOfWork uow, ICurrentUser user, IClock clock,
    ScopeService scope, AuditService audit, AttachmentService attachments, IOptions<AtadOptions> options)
{
    public async Task<(List<CalibrationRow> Rows, BandSummary Summary)> SearchAsync(string? text, StatusBand? band, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var today = clock.Today;
        var rows = (await assets.CalibrationRowsAsync((await scope.WarehouseIdsAsync(ct)).ToList(), text, ct)).Select(r =>
        {
            var st = CalibrationRules.Status(r.EffectiveDue, r.Last?.Result, today, options.Value.CalibrationWarnDays);
            return new CalibrationRow(r, st, CalibrationRules.Band(st), r.EffectiveDue is { } d ? d.DayNumber - today.DayNumber : null);
        }).ToList();
        var summary = new BandSummary(rows.Count(r => r.Band == StatusBand.Red), rows.Count(r => r.Band == StatusBand.Orange), rows.Count(r => r.Band == StatusBand.Green), 0);
        if (band is { } b) rows = rows.Where(r => r.Band == b).ToList();
        return (rows.OrderByDescending(r => r.Band).ThenBy(r => r.DaysLeft ?? int.MinValue).ToList(), summary);
    }

    public async Task<(Asset Asset, CalibrationRow Row, List<CalibrationRecord> Records, List<CalibrationExtension> Extensions)> DetailsAsync(int assetId, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var asset = await assets.GetAsync(assetId, ct) ?? throw DomainException.NotFound("asset");
        await scope.EnsureWarehouseAsync(asset.WarehouseId, ct);
        var (rows, _) = await SearchAsync(asset.AssetNo, null, ct);
        var row = rows.FirstOrDefault(r => r.Source.Asset.Id == assetId) ?? throw DomainException.NotFound("asset");
        return (asset, row, await assets.RecordsAsync(assetId, ct), await assets.ExtensionsAsync(assetId, ct));
    }

    public async Task<CalibrationRecord> RecordAsync(int assetId, DateOnly calibratedOn, CalibrationResult result, string? certificateNo, string? lab, FileUpload? certificate, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.AssetManage);
        var asset = await assets.GetAsync(assetId, ct) ?? throw DomainException.NotFound("asset");
        await scope.EnsureWarehouseAsync(asset.WarehouseId, ct);
        if (asset.Item is not { CalibrationRequired: true, CalibrationMonths: > 0 } item) throw new DomainException("NOT_CALIBRATED_ITEM");
        if (calibratedOn > clock.Today) throw new DomainException("CAL_DATE_FUTURE");
        var rec = new CalibrationRecord
        {
            AssetId = asset.Id, CalibratedOn = calibratedOn, NextDue = CalibrationRules.NextDue(calibratedOn, item.CalibrationMonths!.Value),
            Result = result, CertificateNo = string.IsNullOrWhiteSpace(certificateNo) ? null : Guard.Clean(certificateNo, 60),
            Lab = string.IsNullOrWhiteSpace(lab) ? null : Guard.Clean(lab, 120), RecordedBy = user.UserName, CreatedAt = clock.UtcNow,
        };
        await assets.AddAsync(rec, ct);
        await uow.SaveChangesAsync(ct);
        if (certificate is not null) await attachments.SaveAsync(AttachmentOwner.CalibrationRecord, rec.Id, AttachmentKind.CalibrationCertificate, certificate, ct);
        await audit.LogAsync("CAL.RECORD", "Asset", asset.AssetNo, $"result={result};due={rec.NextDue:yyyy-MM-dd}", ct: ct);
        return rec;
    }

    public async Task<CalibrationExtension> RequestExtensionAsync(int assetId, int days, string reason, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.AssetManage);
        var (asset, row, _, exts) = await DetailsAsync(assetId, ct);
        if (row.Source.EffectiveDue is not { } due) throw new DomainException("EXT_NO_RECORD");
        if (days < 1 || days > options.Value.CalibrationMaxExtensionDays) throw new DomainException("EXT_DAYS_RANGE");
        reason = Guard.Clean(reason, 500);
        if (reason.Length < CalibrationRules.MinReasonLength) throw new DomainException("REASON_REQUIRED");
        if (exts.Any(e => e.Status == ApprovalStatus.Pending)) throw DomainException.Conflict("EXT_PENDING_EXISTS");
        var e = new CalibrationExtension
        {
            AssetId = asset.Id, RequestedDays = days, Reason = reason, CurrentDue = due, NewDue = due.AddDays(days),
            RequestedBy = user.UserName, RequestedAt = clock.UtcNow,
        };
        await assets.AddAsync(e, ct);
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("CAL.EXT.REQUEST", "Asset", asset.AssetNo, $"days={days}", ct: ct);
        return e;
    }

    public async Task<Attachment> UploadExtensionCertificateAsync(int extensionId, FileUpload file, CancellationToken ct = default)
    {
        if (!user.Has(Permissions.AssetManage) && !user.Has(Permissions.Approve)) throw DomainException.Forbidden("PERMISSION_DENIED");
        var e = await assets.ExtensionAsync(extensionId, ct) ?? throw DomainException.NotFound("extension");
        await scope.EnsureWarehouseAsync(e.Asset!.WarehouseId, ct);
        if (e.Status != ApprovalStatus.Pending) throw DomainException.Conflict("INVALID_STATUS");
        return await attachments.SaveAsync(AttachmentOwner.CalibrationExtension, e.Id, AttachmentKind.CalibrationCertificate, file, ct);
    }

    public async Task DecideExtensionAsync(int extensionId, bool approve, string note, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.Approve);
        var e = await assets.ExtensionAsync(extensionId, ct) ?? throw DomainException.NotFound("extension");
        await scope.EnsureWarehouseAsync(e.Asset!.WarehouseId, ct);
        if (e.Status != ApprovalStatus.Pending) throw DomainException.Conflict("INVALID_STATUS");
        if (e.RequestedBy == user.UserName && user.Role != Roles.Admin) throw DomainException.Forbidden("SOD_SELF_APPROVAL");
        note = Guard.Clean(note, 500);
        if (note.Length < 3) throw new DomainException("NOTE_REQUIRED");
        if (approve && !await files.AnyAsync(AttachmentOwner.CalibrationExtension, e.Id, AttachmentKind.CalibrationCertificate, ct))
            throw DomainException.Conflict("CAL_CERT_REQUIRED");
        e.Status = approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        e.DecidedBy = user.UserName; e.DecidedAt = clock.UtcNow; e.DecisionNote = note;
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync(approve ? "CAL.EXT.APPROVE" : "CAL.EXT.REJECT", "Asset", e.Asset.AssetNo, null, ct: ct);
    }
}

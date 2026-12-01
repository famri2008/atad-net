using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Atad.DataAccess.Repositories;

// All queries use LINQ → parameterized SQL. No string-concatenated SQL anywhere in this layer.

internal static class PagingExtensions
{
    public static async Task<PagedResult<T>> ToPageAsync<T>(this IQueryable<T> q, PageRequest p, CancellationToken ct)
    {
        var total = await q.CountAsync(ct);
        var rows = await q.Skip((p.SafePage - 1) * p.SafeSize).Take(p.SafeSize).ToListAsync(ct);
        return new PagedResult<T>(rows, total, p.SafePage, p.SafeSize);
    }

    /// <summary>Escapes LIKE wildcards so user text is matched literally.</summary>
    public static string LikePattern(string text) =>
        "%" + text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}

internal sealed class OrganizationRepository(AtadDbContext db) : IOrganizationRepository
{
    public Task<List<Unit>> UnitsAsync(CancellationToken ct) => db.Units.AsNoTracking().OrderBy(x => x.Code).ToListAsync(ct);
    public Task<List<Warehouse>> WarehousesAsync(CancellationToken ct) => db.Warehouses.AsNoTracking().Include(x => x.Unit).OrderBy(x => x.Code).ToListAsync(ct);
    public Task<Warehouse?> WarehouseAsync(int id, CancellationToken ct) => db.Warehouses.Include(x => x.Unit).FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<List<Location>> LocationsAsync(int warehouseId, CancellationToken ct) => db.Locations.AsNoTracking().Where(x => x.WarehouseId == warehouseId).OrderBy(x => x.Code).ToListAsync(ct);
    public Task<Location?> LocationAsync(int id, CancellationToken ct) => db.Locations.FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<bool> LocationCodeExistsAsync(int warehouseId, string code, CancellationToken ct) => db.Locations.AnyAsync(x => x.WarehouseId == warehouseId && x.Code == code, ct);
    public Task<bool> UnitCodeExistsAsync(string code, CancellationToken ct) => db.Units.AnyAsync(x => x.Code == code, ct);
    public async Task AddAsync(Unit unit, CancellationToken ct) => await db.Units.AddAsync(unit, ct);
    public async Task AddAsync(Location location, CancellationToken ct) => await db.Locations.AddAsync(location, ct);
    public Task<List<UnitGrant>> GrantsAsync(int userId, CancellationToken ct) => db.UnitGrants.AsNoTracking().Include(x => x.Unit).Where(x => x.UserId == userId).ToListAsync(ct);

    public async Task ReplaceGrantsAsync(int userId, IEnumerable<UnitGrant> grants, CancellationToken ct)
    {
        db.UnitGrants.RemoveRange(await db.UnitGrants.Where(x => x.UserId == userId).ToListAsync(ct));
        foreach (var g in grants) { g.UserId = userId; await db.UnitGrants.AddAsync(g, ct); }
    }
}

internal sealed class CatalogRepository(AtadDbContext db) : ICatalogRepository
{
    public Task<PagedResult<Item>> SearchAsync(ItemQuery q, CancellationToken ct)
    {
        var src = db.Items.AsNoTracking().Where(x => x.Active);
        if (!string.IsNullOrWhiteSpace(q.Text))
        {
            var p = PagingExtensions.LikePattern(q.Text);
            src = src.Where(x => EF.Functions.Like(x.Niin, p, "\\") || EF.Functions.Like(x.NameAr, p, "\\")
                              || EF.Functions.Like(x.NameEn, p, "\\") || EF.Functions.Like(x.Fsc + x.Niin, p, "\\")
                              || (x.Dodic != null && EF.Functions.Like(x.Dodic, p, "\\")));
        }
        if (!string.IsNullOrWhiteSpace(q.Category)) src = src.Where(x => x.Category == q.Category);
        if (q.CalibrationOnly == true) src = src.Where(x => x.CalibrationRequired);
        return src.OrderBy(x => x.Fsc).ThenBy(x => x.Niin).ToPageAsync(q.Page, ct);
    }

    public Task<Item?> GetAsync(int id, CancellationToken ct) => db.Items.FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<bool> NiinExistsAsync(string niin, int? exceptId, CancellationToken ct) => db.Items.AnyAsync(x => x.Niin == niin && x.Id != exceptId, ct);
    public async Task AddAsync(Item item, CancellationToken ct) => await db.Items.AddAsync(item, ct);
    public Task<List<ShelfLifeCode>> ShelfLifeCodesAsync(CancellationToken ct) => db.ShelfLifeCodes.AsNoTracking().OrderBy(x => x.Type).ThenBy(x => x.Months).ToListAsync(ct);
    public Task<List<Item>> ListActiveAsync(CancellationToken ct) => db.Items.AsNoTracking().Where(x => x.Active).OrderBy(x => x.NameAr).ToListAsync(ct);
}

internal sealed class StockRepository(AtadDbContext db) : IStockRepository
{
    private IQueryable<StockBalance> WithRefs() => db.StockBalances.Include(x => x.Item).Include(x => x.Warehouse).Include(x => x.Location);

    public Task<PagedResult<StockBalance>> SearchAsync(StockQuery q, CancellationToken ct)
    {
        var ids = q.WarehouseIds.ToList();
        var src = WithRefs().AsNoTracking().Where(x => x.Quantity > 0 && ids.Contains(x.WarehouseId));
        if (q.WarehouseId is { } w) src = src.Where(x => x.WarehouseId == w);
        if (q.ItemId is { } i) src = src.Where(x => x.ItemId == i);
        if (!string.IsNullOrWhiteSpace(q.Text))
        {
            var p = PagingExtensions.LikePattern(q.Text);
            src = src.Where(x => EF.Functions.Like(x.Item!.Niin, p, "\\") || EF.Functions.Like(x.Item!.NameAr, p, "\\")
                              || EF.Functions.Like(x.Item!.NameEn, p, "\\") || EF.Functions.Like(x.LotNo, p, "\\"));
        }
        return src.OrderBy(x => x.Warehouse!.Code).ThenBy(x => x.Item!.Niin).ThenBy(x => x.LotNo).ToPageAsync(q.Page, ct);
    }

    public Task<List<StockBalance>> ShelfLifeCandidatesAsync(IReadOnlyCollection<int> warehouseIds, int? warehouseId, string? text, CancellationToken ct)
    {
        var ids = warehouseIds.ToList();
        var src = WithRefs().AsNoTracking().Where(x => x.Quantity > 0 && ids.Contains(x.WarehouseId)
                    && x.Item!.Category != "AMMO" && x.Item.SupplyClass != "V"
                    && x.Item.ShelfLifeCode != null && x.Item.ShelfLifeCode != "0");
        if (warehouseId is { } w) src = src.Where(x => x.WarehouseId == w);
        if (!string.IsNullOrWhiteSpace(text))
        {
            var p = PagingExtensions.LikePattern(text);
            src = src.Where(x => EF.Functions.Like(x.Item!.Niin, p, "\\") || EF.Functions.Like(x.Item!.NameAr, p, "\\")
                              || EF.Functions.Like(x.Item!.NameEn, p, "\\") || EF.Functions.Like(x.LotNo, p, "\\"));
        }
        return src.Take(5000).ToListAsync(ct);
    }

    public Task<List<StockBalance>> LotsAsync(int warehouseId, int itemId, CancellationToken ct)
        => db.StockBalances.Include(x => x.Location).Where(x => x.WarehouseId == warehouseId && x.ItemId == itemId && x.Quantity > 0).ToListAsync(ct);

    public Task<StockBalance?> FindAsync(int warehouseId, int locationId, int itemId, string lotNo, string serialNo, string condition, CancellationToken ct)
        => db.StockBalances.FirstOrDefaultAsync(x => x.WarehouseId == warehouseId && x.LocationId == locationId && x.ItemId == itemId
                                                 && x.LotNo == lotNo && x.SerialNo == serialNo && x.Condition == condition, ct);

    public Task<StockBalance?> GetAsync(int id, CancellationToken ct) => WithRefs().FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<bool> SerialOnHandAsync(int itemId, string serialNo, CancellationToken ct) => db.StockBalances.AnyAsync(x => x.ItemId == itemId && x.SerialNo == serialNo && x.Quantity > 0, ct);
    public async Task AddAsync(StockBalance balance, CancellationToken ct) => await db.StockBalances.AddAsync(balance, ct);
    public Task<List<StockBalance>> InLocationAsync(int locationId, CancellationToken ct)
        => db.StockBalances.Include(x => x.Item).Where(x => x.LocationId == locationId && x.Quantity > 0).ToListAsync(ct);
    public Task<List<StockBalance>> ByLotAsync(int warehouseId, int itemId, string lotNo, CancellationToken ct)
        => db.StockBalances.Where(x => x.WarehouseId == warehouseId && x.ItemId == itemId && x.LotNo == lotNo && x.Quantity > 0).ToListAsync(ct);
}

internal sealed class DocumentRepository(AtadDbContext db) : IDocumentRepository
{
    public async Task AddAsync(Document doc, CancellationToken ct) => await db.Documents.AddAsync(doc, ct);

    public Task<Document?> GetAsync(int id, CancellationToken ct) => db.Documents
        .Include(x => x.Warehouse).Include(x => x.ToWarehouse)
        .Include(x => x.Lines).ThenInclude(l => l.Item)
        .Include(x => x.Lines).ThenInclude(l => l.Location)
        .AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<PagedResult<Document>> ListAsync(IReadOnlyCollection<int> warehouseIds, DocumentType? type, PageRequest page, CancellationToken ct)
    {
        var ids = warehouseIds.ToList();
        var q = db.Documents.AsNoTracking().Include(x => x.Warehouse).Include(x => x.ToWarehouse)
            .Where(x => ids.Contains(x.WarehouseId) || (x.ToWarehouseId != null && ids.Contains(x.ToWarehouseId.Value)));
        if (type is { } t) q = q.Where(x => x.Type == t);
        return q.OrderByDescending(x => x.Id).ToPageAsync(page, ct);
    }

    public async Task AddAsync(ReceiptCertificate cert, CancellationToken ct) => await db.ReceiptCertificates.AddAsync(cert, ct);
    public Task<List<ReceiptCertificate>> CertificatesAsync(int documentId, CancellationToken ct) => db.ReceiptCertificates.AsNoTracking().Where(x => x.DocumentId == documentId).ToListAsync(ct);
}

internal sealed class RequisitionRepository(AtadDbContext db) : IRequisitionRepository
{
    public async Task AddAsync(Requisition r, CancellationToken ct) => await db.Requisitions.AddAsync(r, ct);

    public Task<Requisition?> GetAsync(int id, CancellationToken ct) => db.Requisitions
        .Include(x => x.RequestingWarehouse).ThenInclude(w => w!.Unit).Include(x => x.SupplyingWarehouse)
        .Include(x => x.Lines).ThenInclude(l => l.Item).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<PagedResult<Requisition>> ListAsync(IReadOnlyCollection<int> warehouseIds, RequisitionStatus? status, PageRequest page, CancellationToken ct)
    {
        var ids = warehouseIds.ToList();
        var q = db.Requisitions.AsNoTracking().Include(x => x.RequestingWarehouse).ThenInclude(w => w!.Unit).Include(x => x.SupplyingWarehouse)
            .Where(x => ids.Contains(x.RequestingWarehouseId) || ids.Contains(x.SupplyingWarehouseId));
        if (status is { } s) q = q.Where(x => x.Status == s);
        return q.OrderByDescending(x => x.Id).ToPageAsync(page, ct);
    }
}

internal sealed class AssetRepository(AtadDbContext db) : IAssetRepository
{
    public async Task AddAsync(Asset asset, CancellationToken ct) => await db.Assets.AddAsync(asset, ct);
    public Task<Asset?> GetAsync(int id, CancellationToken ct) => db.Assets.Include(x => x.Item).Include(x => x.Warehouse).Include(x => x.HolderUnit).FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<Asset?> FindBySerialAsync(int itemId, string serialNo, CancellationToken ct) => db.Assets.FirstOrDefaultAsync(x => x.ItemId == itemId && x.SerialNo == serialNo, ct);

    public async Task<List<AssetCalibrationRow>> CalibrationRowsAsync(IReadOnlyCollection<int> warehouseIds, string? text, CancellationToken ct)
    {
        var ids = warehouseIds.ToList();
        var q = db.Assets.AsNoTracking().Include(x => x.Item).Include(x => x.Warehouse).Include(x => x.HolderUnit)
            .Where(x => x.Active && x.Item!.CalibrationRequired && ids.Contains(x.WarehouseId));
        if (!string.IsNullOrWhiteSpace(text))
        {
            var p = PagingExtensions.LikePattern(text);
            q = q.Where(x => EF.Functions.Like(x.AssetNo, p, "\\") || EF.Functions.Like(x.SerialNo, p, "\\")
                          || EF.Functions.Like(x.Item!.NameAr, p, "\\") || EF.Functions.Like(x.Item!.NameEn, p, "\\") || EF.Functions.Like(x.Item!.Niin, p, "\\"));
        }
        var assets = await q.Take(5000).ToListAsync(ct);
        var assetIds = assets.Select(a => a.Id).ToList();
        var records = await db.CalibrationRecords.AsNoTracking().Where(r => assetIds.Contains(r.AssetId)).ToListAsync(ct);
        var exts = await db.CalibrationExtensions.AsNoTracking()
            .Where(e => assetIds.Contains(e.AssetId) && (e.Status == ApprovalStatus.Pending || e.Status == ApprovalStatus.Approved)).ToListAsync(ct);
        var last = records.GroupBy(r => r.AssetId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CalibratedOn).ThenByDescending(r => r.Id).First());
        var pend = exts.Where(e => e.Status == ApprovalStatus.Pending).Select(e => e.AssetId).ToHashSet();
        return assets.Select(a =>
        {
            var l = last.GetValueOrDefault(a.Id);
            var ext = l is null ? null : exts.Where(e => e.AssetId == a.Id && e.Status == ApprovalStatus.Approved && e.CurrentDue >= l.NextDue && e.NewDue != null)
                                            .Max(e => e.NewDue);
            return new AssetCalibrationRow(a, l, ext, pend.Contains(a.Id));
        }).ToList();
    }

    public Task<List<CalibrationRecord>> RecordsAsync(int assetId, CancellationToken ct)
        => db.CalibrationRecords.Where(x => x.AssetId == assetId).OrderByDescending(x => x.CalibratedOn).ThenByDescending(x => x.Id).ToListAsync(ct);
    public async Task AddAsync(CalibrationRecord rec, CancellationToken ct) => await db.CalibrationRecords.AddAsync(rec, ct);
    public Task<CalibrationRecord?> RecordAsync(int id, CancellationToken ct) => db.CalibrationRecords.Include(x => x.Asset).FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<List<CalibrationExtension>> ExtensionsAsync(int assetId, CancellationToken ct)
        => db.CalibrationExtensions.Where(x => x.AssetId == assetId).OrderByDescending(x => x.Id).ToListAsync(ct);
    public Task<CalibrationExtension?> ExtensionAsync(int id, CancellationToken ct) => db.CalibrationExtensions.Include(x => x.Asset).FirstOrDefaultAsync(x => x.Id == id, ct);
    public async Task AddAsync(CalibrationExtension ext, CancellationToken ct) => await db.CalibrationExtensions.AddAsync(ext, ct);
}

internal sealed class LotExtensionRepository(AtadDbContext db) : ILotExtensionRepository
{
    public async Task AddAsync(LotExtension ext, CancellationToken ct) => await db.LotExtensions.AddAsync(ext, ct);
    public Task<LotExtension?> GetAsync(int id, CancellationToken ct) => db.LotExtensions.Include(x => x.Item).Include(x => x.Warehouse).FirstOrDefaultAsync(x => x.Id == id, ct);

    public Task<List<LotExtension>> ListAsync(IReadOnlyCollection<int> warehouseIds, ApprovalStatus? status, CancellationToken ct)
    {
        var ids = warehouseIds.ToList();
        var q = db.LotExtensions.AsNoTracking().Include(x => x.Item).Include(x => x.Warehouse).Where(x => ids.Contains(x.WarehouseId));
        if (status is { } s) q = q.Where(x => x.Status == s);
        return q.OrderByDescending(x => x.Id).Take(500).ToListAsync(ct);
    }

    public Task<bool> HasPendingAsync(int warehouseId, int itemId, string lotNo, CancellationToken ct)
        => db.LotExtensions.AnyAsync(x => x.WarehouseId == warehouseId && x.ItemId == itemId && x.LotNo == lotNo && (x.Status == ApprovalStatus.Pending || x.Status == ApprovalStatus.Inspected), ct);
}

internal sealed class AttachmentRepository(AtadDbContext db) : IAttachmentRepository
{
    public async Task AddAsync(Attachment a, CancellationToken ct) => await db.Attachments.AddAsync(a, ct);
    public Task<Attachment?> GetAsync(int id, CancellationToken ct) => db.Attachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
    public Task<List<Attachment>> ListAsync(AttachmentOwner owner, int ownerId, CancellationToken ct)
        => db.Attachments.AsNoTracking().Where(x => x.OwnerType == owner && x.OwnerId == ownerId).OrderBy(x => x.Id).ToListAsync(ct);
    public Task<bool> AnyAsync(AttachmentOwner owner, int ownerId, AttachmentKind kind, CancellationToken ct)
        => db.Attachments.AnyAsync(x => x.OwnerType == owner && x.OwnerId == ownerId && x.Kind == kind, ct);
}

internal sealed class AuditRepository(AtadDbContext db) : IAuditRepository
{
    public async Task AddAsync(AuditEntry e, CancellationToken ct) => await db.AuditEntries.AddAsync(e, ct);

    public Task<PagedResult<AuditEntry>> SearchAsync(AuditQuery q, CancellationToken ct)
    {
        var src = db.AuditEntries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q.UserName)) src = src.Where(x => x.UserName == q.UserName.Trim());
        if (!string.IsNullOrWhiteSpace(q.Action)) src = src.Where(x => x.Action.StartsWith(q.Action.Trim()));
        return src.OrderByDescending(x => x.Id).ToPageAsync(q.Page, ct);
    }
}

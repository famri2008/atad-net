using Atad.Domain.Entities;
using Atad.Domain.Enums;

namespace Atad.Domain.Abstractions;

/// <summary>Time source (testable). "Today" is evaluated in the configured operating time zone.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
    DateOnly Today { get; }
}

/// <summary>The authenticated principal as seen by the business layer.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    int UserId { get; }
    string UserName { get; }
    string Role { get; }
    string? IpAddress { get; }
    bool Has(string permission);
}

public interface ITransaction : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
}

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);
    Task<ITransaction> BeginTransactionAsync(CancellationToken ct = default);
    /// <summary>Atomically increments and returns a named counter (used for document numbers).</summary>
    Task<int> NextSequenceAsync(string key, CancellationToken ct = default);
}

public record PageRequest(int Page = 1, int Size = 50)
{
    public int SafePage => Math.Max(1, Page);
    public int SafeSize => Math.Clamp(Size, 1, 500);
}

public record PagedResult<T>(IReadOnlyList<T> Rows, int Total, int Page, int Size);

public interface IOrganizationRepository
{
    Task<List<Unit>> UnitsAsync(CancellationToken ct = default);
    Task<List<Warehouse>> WarehousesAsync(CancellationToken ct = default);
    Task<Warehouse?> WarehouseAsync(int id, CancellationToken ct = default);
    Task<List<Location>> LocationsAsync(int warehouseId, CancellationToken ct = default);
    Task<Location?> LocationAsync(int id, CancellationToken ct = default);
    Task<bool> LocationCodeExistsAsync(int warehouseId, string code, CancellationToken ct = default);
    Task<bool> UnitCodeExistsAsync(string code, CancellationToken ct = default);
    Task AddAsync(Unit unit, CancellationToken ct = default);
    Task AddAsync(Location location, CancellationToken ct = default);
    Task<List<UnitGrant>> GrantsAsync(int userId, CancellationToken ct = default);
    Task ReplaceGrantsAsync(int userId, IEnumerable<UnitGrant> grants, CancellationToken ct = default);
}

public record ItemQuery(string? Text, string? Category, bool? CalibrationOnly, PageRequest Page);

public interface ICatalogRepository
{
    Task<PagedResult<Item>> SearchAsync(ItemQuery q, CancellationToken ct = default);
    Task<Item?> GetAsync(int id, CancellationToken ct = default);
    Task<bool> NiinExistsAsync(string niin, int? exceptId, CancellationToken ct = default);
    Task AddAsync(Item item, CancellationToken ct = default);
    Task<List<ShelfLifeCode>> ShelfLifeCodesAsync(CancellationToken ct = default);
    Task<List<Item>> ListActiveAsync(CancellationToken ct = default);
}

public record StockQuery(IReadOnlyCollection<int> WarehouseIds, int? WarehouseId, int? ItemId, string? Text, bool ShelfLifeOnly, PageRequest Page);

public interface IStockRepository
{
    /// <summary>Balances with Item, Warehouse and Location loaded.</summary>
    Task<PagedResult<StockBalance>> SearchAsync(StockQuery q, CancellationToken ct = default);
    Task<List<StockBalance>> ShelfLifeCandidatesAsync(IReadOnlyCollection<int> warehouseIds, int? warehouseId, string? text, CancellationToken ct = default);
    Task<List<StockBalance>> LotsAsync(int warehouseId, int itemId, CancellationToken ct = default);
    Task<StockBalance?> FindAsync(int warehouseId, int locationId, int itemId, string lotNo, string serialNo, string condition, CancellationToken ct = default);
    Task<StockBalance?> GetAsync(int id, CancellationToken ct = default);
    Task<bool> SerialOnHandAsync(int itemId, string serialNo, CancellationToken ct = default);
    Task AddAsync(StockBalance balance, CancellationToken ct = default);
    Task<List<StockBalance>> InLocationAsync(int locationId, CancellationToken ct = default);
    Task<List<StockBalance>> ByLotAsync(int warehouseId, int itemId, string lotNo, CancellationToken ct = default);
}

public interface IDocumentRepository
{
    Task AddAsync(Document doc, CancellationToken ct = default);
    Task<Document?> GetAsync(int id, CancellationToken ct = default);
    Task<PagedResult<Document>> ListAsync(IReadOnlyCollection<int> warehouseIds, DocumentType? type, PageRequest page, CancellationToken ct = default);
    Task AddAsync(ReceiptCertificate cert, CancellationToken ct = default);
    Task<List<ReceiptCertificate>> CertificatesAsync(int documentId, CancellationToken ct = default);
}

public interface IRequisitionRepository
{
    Task AddAsync(Requisition r, CancellationToken ct = default);
    Task<Requisition?> GetAsync(int id, CancellationToken ct = default);
    Task<PagedResult<Requisition>> ListAsync(IReadOnlyCollection<int> warehouseIds, RequisitionStatus? status, PageRequest page, CancellationToken ct = default);
}

/// <summary>Asset + last calibration; ExtendedDue is set when an approved extension moved the current due date.</summary>
public record AssetCalibrationRow(Asset Asset, CalibrationRecord? Last, DateOnly? ExtendedDue, bool HasPendingExtension)
{
    public DateOnly? EffectiveDue => ExtendedDue ?? Last?.NextDue;
}

public interface IAssetRepository
{
    Task AddAsync(Asset asset, CancellationToken ct = default);
    Task<Asset?> GetAsync(int id, CancellationToken ct = default);
    Task<Asset?> FindBySerialAsync(int itemId, string serialNo, CancellationToken ct = default);
    Task<List<AssetCalibrationRow>> CalibrationRowsAsync(IReadOnlyCollection<int> warehouseIds, string? text, CancellationToken ct = default);
    Task<List<CalibrationRecord>> RecordsAsync(int assetId, CancellationToken ct = default);
    Task AddAsync(CalibrationRecord rec, CancellationToken ct = default);
    Task<CalibrationRecord?> RecordAsync(int id, CancellationToken ct = default);
    Task<List<CalibrationExtension>> ExtensionsAsync(int assetId, CancellationToken ct = default);
    Task<CalibrationExtension?> ExtensionAsync(int id, CancellationToken ct = default);
    Task AddAsync(CalibrationExtension ext, CancellationToken ct = default);
}

public interface ILotExtensionRepository
{
    Task AddAsync(LotExtension ext, CancellationToken ct = default);
    Task<LotExtension?> GetAsync(int id, CancellationToken ct = default);
    Task<List<LotExtension>> ListAsync(IReadOnlyCollection<int> warehouseIds, ApprovalStatus? status, CancellationToken ct = default);
    Task<bool> HasPendingAsync(int warehouseId, int itemId, string lotNo, CancellationToken ct = default);
}

public interface IAttachmentRepository
{
    Task AddAsync(Attachment a, CancellationToken ct = default);
    Task<Attachment?> GetAsync(int id, CancellationToken ct = default);
    Task<List<Attachment>> ListAsync(AttachmentOwner owner, int ownerId, CancellationToken ct = default);
    Task<bool> AnyAsync(AttachmentOwner owner, int ownerId, AttachmentKind kind, CancellationToken ct = default);
}

public record AuditQuery(string? UserName, string? Action, PageRequest Page);

public interface IAuditRepository
{
    Task AddAsync(AuditEntry e, CancellationToken ct = default);
    Task<PagedResult<AuditEntry>> SearchAsync(AuditQuery q, CancellationToken ct = default);
}

/// <summary>Binary storage for attachment content. Implementations must confine all paths to their root.</summary>
public interface IAttachmentStore
{
    string Root { get; }
    Task SaveAsync(string storedName, Stream content, CancellationToken ct = default);
    Stream? OpenRead(string storedName);
    void Delete(string storedName);
}

using Atad.DataAccess.Identity;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Atad.DataAccess;

/// <summary>
/// Provider-neutral EF Core model (Identity + domain). Provider-specific subclasses
/// (<see cref="SqliteAtadDbContext"/>, <see cref="SqlServerAtadDbContext"/>) own their migrations.
/// </summary>
public class AtadDbContext : IdentityDbContext<AtadUser, IdentityRole<int>, int>
{
    public AtadDbContext(DbContextOptions options) : base(options) { }

    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<UnitGrant> UnitGrants => Set<UnitGrant>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<ShelfLifeCode> ShelfLifeCodes => Set<ShelfLifeCode>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentLine> DocumentLines => Set<DocumentLine>();
    public DbSet<ReceiptCertificate> ReceiptCertificates => Set<ReceiptCertificate>();
    public DbSet<Asset> Assets => Set<Asset>();
    public DbSet<Requisition> Requisitions => Set<Requisition>();
    public DbSet<RequisitionLine> RequisitionLines => Set<RequisitionLine>();
    public DbSet<CalibrationRecord> CalibrationRecords => Set<CalibrationRecord>();
    public DbSet<CalibrationExtension> CalibrationExtensions => Set<CalibrationExtension>();
    public DbSet<LotExtension> LotExtensions => Set<LotExtension>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<Sequence> Sequences => Set<Sequence>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Enums are stored as readable strings (stable across reorderings, easy to audit).
        b.Properties<DocumentType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<DocumentStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<RequisitionStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<ApprovalStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<CalibrationResult>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<AttachmentOwner>().HaveConversion<string>().HaveMaxLength(30);
        b.Properties<AttachmentKind>().HaveConversion<string>().HaveMaxLength(30);
        b.Properties<decimal>().HavePrecision(18, 3);
    }

    protected override void OnModelCreating(ModelBuilder m)
    {
        base.OnModelCreating(m);
        m.ApplyConfigurationsFromAssembly(typeof(AtadDbContext).Assembly);
    }
}

/// <summary>SQLite (portable, single-file) — default for USB / single-machine deployments.</summary>
public class SqliteAtadDbContext : AtadDbContext
{
    public SqliteAtadDbContext(DbContextOptions<SqliteAtadDbContext> options) : base(options) { }

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        base.ConfigureConventions(b);
        // SQLite has no native decimal; store as REAL so ORDER BY / SUM translate server-side.
        b.Properties<decimal>().HaveConversion<double>();
    }
}

/// <summary>SQL Server — for multi-user server deployments.</summary>
public class SqlServerAtadDbContext : AtadDbContext
{
    public SqlServerAtadDbContext(DbContextOptions<SqlServerAtadDbContext> options) : base(options) { }
}

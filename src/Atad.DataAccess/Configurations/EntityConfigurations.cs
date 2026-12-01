using Atad.DataAccess.Identity;
using Atad.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atad.DataAccess.Configurations;

internal sealed class UserConfig : IEntityTypeConfiguration<AtadUser>
{
    public void Configure(EntityTypeBuilder<AtadUser> b)
    {
        b.Property(x => x.Rank).HasMaxLength(40);
        b.Property(x => x.Position).HasMaxLength(120);
        b.Property(x => x.RoleCode).HasMaxLength(30).IsRequired();
    }
}

internal sealed class UnitConfig : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> b)
    {
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(200);
        b.Property(x => x.Echelon).HasMaxLength(30);
        b.Property(x => x.Dodaac).HasMaxLength(6);
        b.Property(x => x.Uic).HasMaxLength(6);
        b.HasOne(x => x.Parent).WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class WarehouseConfig : IEntityTypeConfiguration<Warehouse>
{
    public void Configure(EntityTypeBuilder<Warehouse> b)
    {
        b.Property(x => x.Code).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.NameAr).HasMaxLength(200).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(200);
        b.Property(x => x.Level).HasMaxLength(10);
        b.Property(x => x.Kind).HasMaxLength(10);
        b.Property(x => x.Dodaac).HasMaxLength(6);
        b.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.SupplierWarehouse).WithMany().HasForeignKey(x => x.SupplierWarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LocationConfig : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.Property(x => x.Code).HasMaxLength(40).IsRequired();
        b.Property(x => x.Type).HasMaxLength(20);
        b.Property(x => x.AllowedHazardDivisions).HasMaxLength(60);
        b.Property(x => x.SecurityLevel).HasMaxLength(20);
        b.HasIndex(x => new { x.WarehouseId, x.Code }).IsUnique();
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class UnitGrantConfig : IEntityTypeConfiguration<UnitGrant>
{
    public void Configure(EntityTypeBuilder<UnitGrant> b)
    {
        b.HasIndex(x => new { x.UserId, x.UnitId }).IsUnique();
        b.HasOne<AtadUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Unit).WithMany().HasForeignKey(x => x.UnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ItemConfig : IEntityTypeConfiguration<Item>
{
    public void Configure(EntityTypeBuilder<Item> b)
    {
        b.Property(x => x.Fsc).HasMaxLength(4).IsRequired();
        b.Property(x => x.Niin).HasMaxLength(9).IsRequired();
        b.HasIndex(x => x.Niin).IsUnique();
        b.Property(x => x.NameAr).HasMaxLength(250).IsRequired();
        b.Property(x => x.NameEn).HasMaxLength(250);
        b.Property(x => x.UnitOfIssue).HasMaxLength(2);
        b.Property(x => x.SupplyClass).HasMaxLength(4);
        b.Property(x => x.Category).HasMaxLength(20);
        b.Property(x => x.Dodic).HasMaxLength(4);
        b.Property(x => x.HazardDivision).HasMaxLength(5);
        b.Property(x => x.CompatibilityGroup).HasMaxLength(1);
        b.Property(x => x.UnNumber).HasMaxLength(8);
        b.Property(x => x.Ciic).HasMaxLength(1);
        b.Property(x => x.Demil).HasMaxLength(1);
        b.Property(x => x.ShelfLifeCode).HasMaxLength(1);
        b.Property(x => x.Hmic).HasMaxLength(1);
        b.Property(x => x.PartNumber).HasMaxLength(40);
        b.Property(x => x.Cage).HasMaxLength(5);
        b.Property(x => x.CalibrationStandard).HasMaxLength(120);
        b.Ignore(x => x.Nsn);
        b.Ignore(x => x.IsAmmunition);
    }
}

internal sealed class ShelfLifeCodeConfig : IEntityTypeConfiguration<ShelfLifeCode>
{
    public void Configure(EntityTypeBuilder<ShelfLifeCode> b)
    {
        b.HasKey(x => x.Code);
        b.Property(x => x.Code).HasMaxLength(1);
        b.Property(x => x.Type).HasMaxLength(2);
        b.Property(x => x.Receipt85).HasMaxLength(10);
    }
}

internal sealed class StockBalanceConfig : IEntityTypeConfiguration<StockBalance>
{
    public void Configure(EntityTypeBuilder<StockBalance> b)
    {
        b.Property(x => x.LotNo).HasMaxLength(40);
        b.Property(x => x.SerialNo).HasMaxLength(40);
        b.Property(x => x.Condition).HasMaxLength(1);
        b.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
        b.HasIndex(x => new { x.WarehouseId, x.ItemId, x.LotNo });
        b.HasIndex(x => new { x.WarehouseId, x.LocationId, x.ItemId, x.LotNo, x.SerialNo, x.Condition }).IsUnique();
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class DocumentConfig : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> b)
    {
        b.Property(x => x.Number).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.Dic).HasMaxLength(3);
        b.Property(x => x.PurchaseOrderNo).HasMaxLength(40);
        b.Property(x => x.Reference).HasMaxLength(60);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.CreatedBy).HasMaxLength(64);
        b.Property(x => x.PostedBy).HasMaxLength(64);
        b.Property(x => x.ReceivedBy).HasMaxLength(64);
        b.HasIndex(x => new { x.WarehouseId, x.Type });
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ToWarehouse).WithMany().HasForeignKey(x => x.ToWarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class DocumentLineConfig : IEntityTypeConfiguration<DocumentLine>
{
    public void Configure(EntityTypeBuilder<DocumentLine> b)
    {
        b.Property(x => x.LotNo).HasMaxLength(40);
        b.Property(x => x.SerialNo).HasMaxLength(40);
        b.Property(x => x.Condition).HasMaxLength(1);
        b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReceiptCertificateConfig : IEntityTypeConfiguration<ReceiptCertificate>
{
    public void Configure(EntityTypeBuilder<ReceiptCertificate> b)
    {
        b.Property(x => x.LotNo).HasMaxLength(40);
        b.Property(x => x.SerialNo).HasMaxLength(40);
        b.Property(x => x.CertificateNo).HasMaxLength(60).IsRequired();
        b.Property(x => x.Issuer).HasMaxLength(120);
        b.HasIndex(x => x.DocumentId);
        b.HasOne<Document>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Attachment>().WithMany().HasForeignKey(x => x.AttachmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AssetConfig : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> b)
    {
        b.Property(x => x.AssetNo).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.AssetNo).IsUnique();
        b.Property(x => x.SerialNo).HasMaxLength(40);
        b.HasIndex(x => new { x.ItemId, x.SerialNo });
        b.Property(x => x.Status).HasMaxLength(20);
        b.Property(x => x.Condition).HasMaxLength(1);
        b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.HolderUnit).WithMany().HasForeignKey(x => x.HolderUnitId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RequisitionConfig : IEntityTypeConfiguration<Requisition>
{
    public void Configure(EntityTypeBuilder<Requisition> b)
    {
        b.Property(x => x.Number).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.Number).IsUnique();
        b.Property(x => x.Justification).HasMaxLength(500);
        b.Property(x => x.RequestedBy).HasMaxLength(64);
        b.Property(x => x.DecidedBy).HasMaxLength(64);
        b.Property(x => x.DecisionNote).HasMaxLength(500);
        b.HasOne(x => x.RequestingWarehouse).WithMany().HasForeignKey(x => x.RequestingWarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.SupplyingWarehouse).WithMany().HasForeignKey(x => x.SupplyingWarehouseId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.RequisitionId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class RequisitionLineConfig : IEntityTypeConfiguration<RequisitionLine>
{
    public void Configure(EntityTypeBuilder<RequisitionLine> b)
        => b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
}

internal sealed class CalibrationRecordConfig : IEntityTypeConfiguration<CalibrationRecord>
{
    public void Configure(EntityTypeBuilder<CalibrationRecord> b)
    {
        b.Property(x => x.CertificateNo).HasMaxLength(60);
        b.Property(x => x.Lab).HasMaxLength(120);
        b.Property(x => x.RecordedBy).HasMaxLength(64);
        b.HasIndex(x => new { x.AssetId, x.CalibratedOn });
        b.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CalibrationExtensionConfig : IEntityTypeConfiguration<CalibrationExtension>
{
    public void Configure(EntityTypeBuilder<CalibrationExtension> b)
    {
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.RequestedBy).HasMaxLength(64);
        b.Property(x => x.DecidedBy).HasMaxLength(64);
        b.Property(x => x.DecisionNote).HasMaxLength(500);
        b.HasIndex(x => new { x.AssetId, x.Status });
        b.HasOne(x => x.Asset).WithMany().HasForeignKey(x => x.AssetId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LotExtensionConfig : IEntityTypeConfiguration<LotExtension>
{
    public void Configure(EntityTypeBuilder<LotExtension> b)
    {
        b.Property(x => x.LotNo).HasMaxLength(40).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        b.Property(x => x.InspectionNote).HasMaxLength(500);
        b.Property(x => x.InspectedBy).HasMaxLength(64);
        b.Property(x => x.RequestedBy).HasMaxLength(64);
        b.Property(x => x.DecidedBy).HasMaxLength(64);
        b.Property(x => x.DecisionNote).HasMaxLength(500);
        b.HasIndex(x => new { x.WarehouseId, x.ItemId, x.LotNo, x.Status });
        b.HasOne(x => x.Item).WithMany().HasForeignKey(x => x.ItemId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class AttachmentConfig : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> b)
    {
        b.Property(x => x.OriginalName).HasMaxLength(200).IsRequired();
        b.Property(x => x.StoredName).HasMaxLength(80).IsRequired();
        b.HasIndex(x => x.StoredName).IsUnique();
        b.Property(x => x.ContentType).HasMaxLength(100);
        b.Property(x => x.Sha256).HasMaxLength(64);
        b.Property(x => x.UploadedBy).HasMaxLength(64);
        b.HasIndex(x => new { x.OwnerType, x.OwnerId });
    }
}

internal sealed class AuditEntryConfig : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        b.Property(x => x.UserName).HasMaxLength(64);
        b.Property(x => x.Action).HasMaxLength(60).IsRequired();
        b.Property(x => x.Entity).HasMaxLength(60);
        b.Property(x => x.EntityId).HasMaxLength(40);
        b.Property(x => x.Details).HasMaxLength(1000);
        b.Property(x => x.IpAddress).HasMaxLength(45);
        b.HasIndex(x => x.At);
        b.HasIndex(x => new { x.UserName, x.Action });
        // Append-only triggers are created by the Initial migration; declaring them stops EF using OUTPUT clauses on SQL Server.
        b.ToTable(t =>
        {
            t.HasTrigger("TR_AuditEntries_AppendOnly");
            t.HasTrigger("TR_AuditEntries_NoUpdate");
            t.HasTrigger("TR_AuditEntries_NoDelete");
        });
    }
}

internal sealed class SequenceConfig : IEntityTypeConfiguration<Sequence>
{
    public void Configure(EntityTypeBuilder<Sequence> b)
    {
        b.HasKey(x => x.Key);
        b.Property(x => x.Key).HasMaxLength(40);
        b.Property(x => x.Value).IsConcurrencyToken();
    }
}

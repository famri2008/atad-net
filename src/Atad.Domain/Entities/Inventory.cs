using Atad.Domain.Enums;

namespace Atad.Domain.Entities;

/// <summary>On-hand balance per warehouse / location / item / lot / serial / condition.</summary>
public class StockBalance
{
    public int Id { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public int LocationId { get; set; }
    public Location? Location { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public string LotNo { get; set; } = "";
    public string SerialNo { get; set; } = "";
    public string Condition { get; set; } = "A";        // supply condition code A..H, J...
    public decimal Quantity { get; set; }
    public DateOnly? Expiry { get; set; }
    public DateOnly? ManufacturedOn { get; set; }
    public bool Opened { get; set; }                    // opened packages cannot be extended
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
}

/// <summary>Stock document header (receipt, issue, transfer, adjustment...).</summary>
public class Document
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public DocumentType Type { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Draft;
    public string Dic { get; set; } = "";               // document identifier code
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public int? ToWarehouseId { get; set; }
    public Warehouse? ToWarehouse { get; set; }
    public int? RequisitionId { get; set; }
    public string? PurchaseOrderNo { get; set; }
    public bool NotDueIn { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? PostedBy { get; set; }
    public DateTime? PostedAt { get; set; }
    public string? ReceivedBy { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public List<DocumentLine> Lines { get; set; } = new();
}

public class DocumentLine
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public int? LocationId { get; set; }
    public Location? Location { get; set; }
    public int? ToLocationId { get; set; }
    public string LotNo { get; set; } = "";
    public string SerialNo { get; set; } = "";
    public string Condition { get; set; } = "A";
    public decimal Quantity { get; set; }
    public DateOnly? Expiry { get; set; }
    public DateOnly? ManufacturedOn { get; set; }
}

/// <summary>Certificate of conformance / fitness uploaded at receipt, linked to item + lot/serial.</summary>
public class ReceiptCertificate
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public int ItemId { get; set; }
    public string LotNo { get; set; } = "";
    public string SerialNo { get; set; } = "";
    public string CertificateNo { get; set; } = "";
    public string? Issuer { get; set; }
    public int AttachmentId { get; set; }
}

/// <summary>Serial-accountable asset (registered automatically at receipt of serial-controlled items).</summary>
public class Asset
{
    public int Id { get; set; }
    public string AssetNo { get; set; } = "";
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public string SerialNo { get; set; } = "";
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public int? LocationId { get; set; }
    public int? HolderUnitId { get; set; }
    public Unit? HolderUnit { get; set; }
    public string Status { get; set; } = "IN_STOCK";
    public string Condition { get; set; } = "A";
    public bool Active { get; set; } = true;
}

/// <summary>Unit-to-supplier requisition (submit → approve with separation of duties → fulfil by transfer).</summary>
public class Requisition
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public int RequestingWarehouseId { get; set; }
    public Warehouse? RequestingWarehouse { get; set; }
    public int SupplyingWarehouseId { get; set; }
    public Warehouse? SupplyingWarehouse { get; set; }
    public int Priority { get; set; } = 13;              // 01..15 priority designator
    public RequisitionStatus Status { get; set; } = RequisitionStatus.New;
    public string Justification { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
    public int? FulfilmentDocumentId { get; set; }
    public List<RequisitionLine> Lines { get; set; } = new();
}

public class RequisitionLine
{
    public int Id { get; set; }
    public int RequisitionId { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public decimal Quantity { get; set; }
    public decimal IssuedQuantity { get; set; }
}

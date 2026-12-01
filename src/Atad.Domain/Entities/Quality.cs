using Atad.Domain.Enums;

namespace Atad.Domain.Entities;

/// <summary>Calibration event of an asset; next due = calibrated on + item calibration months.</summary>
public class CalibrationRecord
{
    public int Id { get; set; }
    public int AssetId { get; set; }
    public Asset? Asset { get; set; }
    public DateOnly CalibratedOn { get; set; }
    public DateOnly NextDue { get; set; }
    public string? CertificateNo { get; set; }
    public string? Lab { get; set; }
    public CalibrationResult Result { get; set; } = CalibrationResult.Pass;
    public string RecordedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>Request to extend a calibration due date (reason, cap, approver ≠ requester, certificate).</summary>
public class CalibrationExtension
{
    public int Id { get; set; }
    public int AssetId { get; set; }
    public Asset? Asset { get; set; }
    public int RequestedDays { get; set; }
    public string Reason { get; set; } = "";
    public DateOnly CurrentDue { get; set; }
    public DateOnly? NewDue { get; set; }
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Pending;
    public string RequestedBy { get; set; } = "";
    public DateTime RequestedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
}

/// <summary>Shelf-life extension of a Type II lot: request (reason) → inspection (PASS/FAIL) → decision (approval requires a certificate).</summary>
public class LotExtension
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public Item? Item { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public string LotNo { get; set; } = "";
    public DateOnly? OldExpiry { get; set; }
    public DateOnly NewExpiry { get; set; }
    public string Reason { get; set; } = "";
    public ApprovalStatus Status { get; set; } = ApprovalStatus.Pending;
    public string RequestedBy { get; set; } = "";
    public DateTime RequestedAt { get; set; }
    public CalibrationResult? InspectionResult { get; set; }
    public string? InspectionNote { get; set; }
    public string? InspectedBy { get; set; }
    public DateTime? InspectedAt { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }
}

/// <summary>Uploaded file metadata; the content lives under the attachments folder with a random stored name.</summary>
public class Attachment
{
    public int Id { get; set; }
    public AttachmentOwner OwnerType { get; set; }
    public int OwnerId { get; set; }
    public AttachmentKind Kind { get; set; }
    public string OriginalName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long Size { get; set; }
    public string Sha256 { get; set; } = "";
    public string UploadedBy { get; set; } = "";
    public DateTime UploadedAt { get; set; }
}

/// <summary>Append-only audit trail (security events and data mutations).</summary>
public class AuditEntry
{
    public long Id { get; set; }
    public DateTime At { get; set; }
    public string UserName { get; set; } = "";
    public string Action { get; set; } = "";
    public string Entity { get; set; } = "";
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
}

/// <summary>Named counters for document numbering.</summary>
public class Sequence
{
    public string Key { get; set; } = "";
    public int Value { get; set; }
}

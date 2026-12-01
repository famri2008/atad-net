namespace Atad.Domain.Enums;

/// <summary>Stock document types carried over from the reference system (old: docs.doc_type).</summary>
public enum DocumentType { Receipt = 1, Issue = 2, Transfer = 3, Adjust = 4, Return = 5, CountAdjust = 6 }

/// <summary>Document life cycle: DRAFT → POSTED; transfers go POSTED(IN_TRANSIT) → RECEIVED.</summary>
public enum DocumentStatus { Draft = 1, Posted = 2, InTransit = 3, Received = 4, Cancelled = 9 }

/// <summary>Requisition life cycle (old: rqns.status).</summary>
public enum RequisitionStatus { New = 1, Submitted = 2, Approved = 3, Processed = 4, Completed = 5, Rejected = 8, Cancelled = 9 }

/// <summary>Approval state used by lot (shelf-life) and calibration extensions.</summary>
public enum ApprovalStatus { Pending = 1, Approved = 2, Rejected = 3, Inspected = 4 }

/// <summary>Visual status band shown in shelf-life and calibration searches.</summary>
public enum StatusBand { Gray = 0, Green = 1, Orange = 2, Red = 3 }

public enum ShelfLifeStatus { NoDate = 0, Valid = 1, Near = 2, Expired = 3, TestDue = 4 }

public enum CalibrationStatus { NoRecord = 0, Valid = 1, DueSoon = 2, Overdue = 3, Failed = 4 }

public enum CalibrationResult { Pass = 1, Limited = 2, Fail = 3 }

/// <summary>What an uploaded file is attached to.</summary>
public enum AttachmentOwner { Document = 1, CalibrationRecord = 2, CalibrationExtension = 3, LotExtension = 4 }

/// <summary>Business meaning of an attachment.</summary>
public enum AttachmentKind { Other = 0, ReceiptCertificate = 1, CalibrationCertificate = 2, ExtensionCertificate = 3 }

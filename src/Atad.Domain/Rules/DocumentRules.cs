using Atad.Domain.Enums;

namespace Atad.Domain.Rules;

/// <summary>Document numbering and identifier codes (DIC) as used by the reference system.</summary>
public static class DocumentRules
{
    public static readonly string[] IssuableConditions = { "A", "B", "C" };
    public static readonly string[] AllConditions = { "A", "B", "C", "D", "E", "F", "G", "H", "J", "K", "L", "M", "N", "P", "Q", "R", "S" };

    public static string Prefix(DocumentType t) => t switch
    {
        DocumentType.Receipt => "RCV",
        DocumentType.Issue => "ISS",
        DocumentType.Transfer => "TRF",
        DocumentType.Adjust => "ADJ",
        DocumentType.Return => "RTN",
        DocumentType.CountAdjust => "CAJ",
        _ => "DOC",
    };

    /// <summary>Julian date stamp YDDD (last digit of year + day of year).</summary>
    public static string Julian(DateOnly d) => $"{d.Year % 10}{d.DayOfYear:000}";

    public static string Number(string prefix, DateOnly d, int seq) => $"{prefix}-{Julian(d)}-{seq:0000}";

    public static string ReceiptDic(bool hasPurchaseOrder, bool fromRequisition, bool notDueIn)
        => hasPurchaseOrder ? "D4S" : fromRequisition ? "D6T" : notDueIn ? "D6Z" : "D4Z";

    public static string Dic(DocumentType t, decimal net = 0) => t switch
    {
        DocumentType.Issue => "D7A",
        DocumentType.Transfer => "A5A",
        DocumentType.Adjust => net < 0 ? "D9B" : "D8B",
        DocumentType.CountAdjust => net < 0 ? "D9A" : "D8A",
        DocumentType.Return => "D6A",
        _ => "D4Z",
    };

    public static bool IsIssuable(string condition) => Array.IndexOf(IssuableConditions, condition) >= 0;
}

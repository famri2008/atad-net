namespace Atad.Domain;

/// <summary>Kind of failure; the Web layer maps it to an HTTP status without leaking internals.</summary>
public enum ErrorKind { Validation = 400, Forbidden = 403, NotFound = 404, Conflict = 409 }

/// <summary>
/// Business-rule violation with a stable error code (e.g. STOCK_EXPIRED, INSUFFICIENT_QTY).
/// Codes are translated for the user by the UI; messages are never stack traces.
/// </summary>
public class DomainException : Exception
{
    public string Code { get; }
    public ErrorKind Kind { get; }

    public DomainException(string code, ErrorKind kind = ErrorKind.Validation, string? message = null)
        : base(message ?? code)
    {
        Code = code;
        Kind = kind;
    }

    public static DomainException NotFound(string what) => new("NOT_FOUND", ErrorKind.NotFound, what);
    public static DomainException Forbidden(string code = "FORBIDDEN") => new(code, ErrorKind.Forbidden);
    public static DomainException Conflict(string code) => new(code, ErrorKind.Conflict);
}

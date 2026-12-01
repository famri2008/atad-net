using System.ComponentModel.DataAnnotations;
using System.Collections;
using Atad.Domain;
using Atad.Domain.Abstractions;

namespace Atad.Business.Common;

/// <summary>Business options (section "Atad"). Thresholds are demo defaults pending approval by the competent authority.</summary>
public sealed class AtadOptions
{
    public const string Section = "Atad";
    /// <summary>IANA/Windows time-zone id used to evaluate "today" (default Asia/Riyadh).</summary>
    public string TimeZone { get; set; } = "Asia/Riyadh";
    public int ShelfLifeNearDays { get; set; } = 90;
    public int ConditionBDays { get; set; } = 180;
    public int ConditionCDays { get; set; } = 90;
    public int CalibrationWarnDays { get; set; } = 30;
    public int CalibrationMaxExtensionDays { get; set; } = 180;
    public long MaxUploadBytes { get; set; } = 10 * 1024 * 1024;
    public int BackupRetention { get; set; } = 30;
}

/// <summary>Validation failure with per-field messages (HTTP 400).</summary>
public sealed class ValidationFailedException(IReadOnlyDictionary<string, string[]> errors)
    : DomainException("VALIDATION", ErrorKind.Validation)
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}

/// <summary>Server-side DataAnnotations validation (recursive into lists) — never trust the client.</summary>
public static class Guard
{
    public static void Valid(object model)
    {
        var errors = new Dictionary<string, List<string>>();
        Walk(model, "", errors, 0);
        if (errors.Count > 0)
            throw new ValidationFailedException(errors.ToDictionary(k => k.Key, v => v.Value.ToArray()));
    }

    private static void Walk(object model, string prefix, Dictionary<string, List<string>> errors, int depth)
    {
        if (depth > 4) return;
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        foreach (var r in results)
            foreach (var m in r.MemberNames.DefaultIfEmpty(""))
            {
                var key = prefix + m;
                if (!errors.TryGetValue(key, out var list)) errors[key] = list = new();
                list.Add(r.ErrorMessage ?? "invalid");
            }
        foreach (var p in model.GetType().GetProperties())
            if (p.PropertyType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(p.PropertyType) && p.GetValue(model) is IEnumerable items)
            {
                var i = 0;
                foreach (var it in items)
                {
                    if (it is not null && !it.GetType().IsPrimitive && it is not string) Walk(it, $"{prefix}{p.Name}[{i}].", errors, depth + 1);
                    i++;
                }
            }
    }

    public static void Require(ICurrentUser user, string permission)
    {
        if (!user.IsAuthenticated) throw DomainException.Forbidden("UNAUTHENTICATED");
        if (!user.Has(permission)) throw DomainException.Forbidden("PERMISSION_DENIED");
    }

    public static string Clean(string? s, int max) => (s ?? "").Trim() is var t && t.Length > max ? t[..max] : (s ?? "").Trim();
}

/// <summary>Framework-neutral upload abstraction (the Web layer adapts IFormFile to this).</summary>
public sealed record FileUpload(string FileName, string? ContentType, long Length, Func<Stream> OpenReadStream);

/// <summary>Clock that evaluates "today" in the configured operating time zone.</summary>
public sealed class SystemClock : IClock
{
    private readonly TimeZoneInfo _tz;
    public SystemClock(Microsoft.Extensions.Options.IOptions<AtadOptions> o)
    {
        try { _tz = TimeZoneInfo.FindSystemTimeZoneById(o.Value.TimeZone); }
        catch (Exception) { _tz = TimeZoneInfo.Local; }
    }
    public DateTime UtcNow => DateTime.UtcNow;
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _tz));
}

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Atad.Business.Common;
using Atad.Business.Services;
using Atad.DataAccess;
using Atad.Domain;
using Atad.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Localization;

namespace Atad.Web.Infrastructure;

/// <summary>
/// Maps uncaught business exceptions to status codes (rendered by the status-code page) — clients get a generic,
/// localized message; full details go to the server log only.
/// </summary>
public sealed class DomainExceptionMiddleware(RequestDelegate next, ILogger<DomainExceptionMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try { await next(ctx); }
        catch (DomainException ex) when (!ctx.Response.HasStarted)
        {
            log.LogWarning("Business rule {Code} ({Kind}) on {Path} by {User}", ex.Code, ex.Kind, ctx.Request.Path, ctx.User.Identity?.Name ?? "anonymous");
            if (ex.Kind == ErrorKind.Forbidden)
                await ctx.RequestServices.GetRequiredService<AuditService>().LogAsync("AUTH.DENIED", "Business", ex.Code, ctx.Request.Path.Value);
            ctx.Response.Clear();
            ctx.Response.StatusCode = (int)ex.Kind;
            ctx.Items["atad.error"] = ex.Code;
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException) when (!ctx.Response.HasStarted)
        {
            log.LogWarning("Concurrency conflict on {Path}", ctx.Request.Path);
            ctx.Response.Clear();
            ctx.Response.StatusCode = StatusCodes.Status409Conflict;
            ctx.Items["atad.error"] = "CONCURRENCY";
        }
    }
}

/// <summary>Forces a password change before any other page when the account carries the must-change flag.</summary>
public sealed class MustChangePasswordFilter : IAsyncPageFilter
{
    private static readonly string[] Allowed = { "/Account/ChangePassword", "/Account/Logout", "/Error", "/Status", "/Culture" };
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext ctx, PageHandlerExecutionDelegate next)
    {
        var page = ctx.ActionDescriptor.ViewEnginePath;
        if (ctx.HttpContext.User.HasClaim(AtadClaims.MustChangePassword, "1") && !Allowed.Contains(page))
        {
            ctx.Result = new RedirectToPageResult("/Account/ChangePassword");
            return;
        }
        await next();
    }
}

/// <summary>Base page: runs a business action and converts validation/conflict failures into localized form errors.</summary>
public abstract class AtadPage : PageModel
{
    protected IStringLocalizer L => HttpContext.RequestServices.GetRequiredService<IStringLocalizer<SharedResource>>();

    [TempData] public string? Flash { get; set; }

    protected async Task<IActionResult> Run(Func<Task<IActionResult>> action, Func<Task>? reload = null)
    {
        if (!ModelState.IsValid) { LocalizeModelState(); if (reload is not null) await reload(); return Page(); }
        try { return await action(); }
        catch (ValidationFailedException v)
        {
            foreach (var (field, codes) in v.Errors)
                foreach (var c in codes) ModelState.AddModelError(field, Err(c));
        }
        catch (DomainException d) when (d.Kind is ErrorKind.Validation or ErrorKind.Conflict)
        {
            ModelState.AddModelError("", Err(d.Code));
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            ModelState.AddModelError("", Err("CONCURRENCY"));
            HttpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        }
        catch (DomainException d) when (d.Kind is ErrorKind.Forbidden)
        {
            // Business-rule denial (scope, separation of duties): shown inline with HTTP 403 and audited.
            await HttpContext.RequestServices.GetRequiredService<AuditService>().LogAsync("AUTH.DENIED", "Business", d.Code, HttpContext.Request.Path.Value);
            HttpContext.RequestServices.GetRequiredService<ILogger<AtadPage>>().LogWarning("Business denial {Code} on {Path}", d.Code, HttpContext.Request.Path);
            ModelState.AddModelError("", Err(d.Code));
            HttpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
        }
        if (reload is not null) await reload();
        return Page();
    }

    /// <summary>Replaces DataAnnotations error codes (e.g. NIIN_FORMAT) and framework defaults with localized text.</summary>
    protected void LocalizeModelState()
    {
        foreach (var (_, entry) in ModelState.ToList())
        {
            if (entry is null || entry.Errors.Count == 0) continue;
            var msgs = entry.Errors.Select(e => e.ErrorMessage).ToList();
            entry.Errors.Clear();
            foreach (var m in msgs)
            {
                var text = System.Text.RegularExpressions.Regex.IsMatch(m, "^[A-Za-z_]+$") ? Err(m)
                    : m.Contains("required", StringComparison.OrdinalIgnoreCase) ? L["This field is required."].Value
                    : m.Contains("is not valid", StringComparison.OrdinalIgnoreCase) || m.Contains("must be", StringComparison.OrdinalIgnoreCase) ? L["Invalid value."].Value
                    : m;
                entry.Errors.Add(text);
            }
        }
    }

    protected string Err(string code)
    {
        var s = L["ERR." + code];
        return s.ResourceNotFound ? code : s.Value;
    }
}

/// <summary>Marker type for the shared resource dictionary.</summary>
public sealed class SharedResource;

/// <summary>
/// JSON-dictionary localizer (Resources/ar.json, Resources/en.json). Keys are English UI text or ERR.* codes;
/// a missing translation falls back to the key, so English always renders.
/// </summary>
public sealed class JsonStringLocalizerFactory(IWebHostEnvironment env) : IStringLocalizerFactory
{
    private readonly ConcurrentDictionary<string, Dictionary<string, string>> _cache = new();

    public IStringLocalizer Create(Type resourceSource) => new JsonStringLocalizer(this);
    public IStringLocalizer Create(string baseName, string location) => new JsonStringLocalizer(this);

    internal Dictionary<string, string> For(string lang) => _cache.GetOrAdd(lang, l =>
    {
        var path = Path.Combine(env.ContentRootPath, "Resources", $"{l}.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new() : new();
    });

    private sealed class JsonStringLocalizer(JsonStringLocalizerFactory f) : IStringLocalizer
    {
        public LocalizedString this[string name]
        {
            get
            {
                var found = f.For(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName).TryGetValue(name, out var v)
                            || f.For("en").TryGetValue(name, out v);
                return new LocalizedString(name, found ? v! : name, resourceNotFound: !found);
            }
        }

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.CurrentCulture, this[name].Value, arguments), this[name].ResourceNotFound);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => f.For(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName).Select(kv => new LocalizedString(kv.Key, kv.Value));
    }
}

/// <summary>Database reachability.</summary>
public sealed class DatabaseHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var ok = await scope.ServiceProvider.GetRequiredService<IDatabaseMaintenance>().CanConnectAsync(ct);
        return ok ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("database unreachable");
    }
}

/// <summary>Free disk space in the data folder (backups and attachments need room).</summary>
public sealed class DiskSpaceHealthCheck(StorageOptions storage) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        var free = new DriveInfo(Path.GetPathRoot(storage.DataDirectory)!).AvailableFreeSpace;
        return Task.FromResult(free < 500L * 1024 * 1024 ? HealthCheckResult.Degraded("low disk space") : HealthCheckResult.Healthy());
    }
}

/// <summary>View helpers: culture-independent dates/numbers and light status-band classes.</summary>
public static class Ui
{
    public static string D(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
    public static string D(DateTime? d) => d?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "—";
    public static string N(decimal q) => q.ToString("#,0.###", CultureInfo.InvariantCulture);
    public static string BandClass(StatusBand b) => b switch
    {
        StatusBand.Red => "band band-red",
        StatusBand.Orange => "band band-orange",
        StatusBand.Green => "band band-green",
        _ => "band band-gray",
    };
    public static bool IsArabic => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
    public static string Name(string ar, string en) => IsArabic || string.IsNullOrWhiteSpace(en) ? ar : en;
}

public static class FormFileExtensions
{
    /// <summary>Adapts an uploaded form file to the business-layer upload contract (validation happens in AttachmentService).</summary>
    public static Atad.Business.Common.FileUpload? ToUpload(this IFormFile? f)
        => f is null || f.Length == 0 ? null : new Atad.Business.Common.FileUpload(f.FileName, f.ContentType, f.Length, f.OpenReadStream);
}

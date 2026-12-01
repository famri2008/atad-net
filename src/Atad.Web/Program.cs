using Microsoft.AspNetCore.HttpOverrides;
using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Atad.Business;
using Atad.Business.Services;
using Atad.DataAccess;
using Atad.DataAccess.Identity;
using Atad.DataAccess.Seed;
using Atad.Domain.Abstractions;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Localization;
using Serilog;
using Serilog.Formatting.Compact;

// Published/portable layout: content (wwwroot, Resources) sits next to the binaries; during development it is the project folder.
var portable = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"));
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = portable ? AppContext.BaseDirectory : null });

// ── Configuration: appsettings.json → appsettings.{Env}.json → user secrets (Development) → env vars (ATAD_ prefix) → CLI args
builder.Configuration.AddEnvironmentVariables(prefix: "ATAD_");
var appBase = builder.Environment.ContentRootPath;
var storage = builder.Configuration.GetSection(StorageOptions.Section).Get<StorageOptions>() ?? new StorageOptions();
var dataDir = Atad.DataAccess.DependencyInjection.ResolveDataDirectory(storage, appBase);
Directory.CreateDirectory(dataDir);

// ── Structured logging (JSON console + rolling file under data/logs). No request bodies or secrets are logged.
builder.Host.UseSerilog((ctx, sp, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
    .WriteTo.File(new RenderedCompactJsonFormatter(), Path.Combine(dataDir, "logs", "atad-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30));

var requireHttps = builder.Configuration.GetValue("Security:RequireHttps", true);

// ── Layers: Web → Business → DataAccess → Domain
builder.Services.AddAtadBusiness(builder.Configuration, appBase);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

// ── Identity: PBKDF2 hashing (framework default, 100k+ iterations), strong policy, lockout
builder.Services.AddIdentity<AtadUser, IdentityRole<int>>(o =>
    {
        o.Password.RequiredLength = 12;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = true;
        o.Password.RequireUppercase = true;
        o.Password.RequireNonAlphanumeric = true;
        o.Password.RequiredUniqueChars = 6;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.User.RequireUniqueEmail = false;
        o.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyz0123456789._-";
        o.SignIn.RequireConfirmedAccount = false;
    })
    .AddAtadStores()
    .AddDefaultTokenProviders()
    .AddClaimsPrincipalFactory<AtadClaimsFactory>();
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);   // OWASP 2023 guidance for PBKDF2-SHA512
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "atad.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = requireHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(60);
    o.SlidingExpiration = true;
    o.LoginPath = "/Account/Login";
    o.LogoutPath = "/Account/Logout";
    o.AccessDeniedPath = "/Account/AccessDenied";
});
builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "atad.xsrf";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = requireHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
});
builder.Services.AddDataProtection().SetApplicationName("ATAD").PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));

// ── Authorization: everything requires an authenticated user unless explicitly anonymous (fail closed)
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationMiddlewareResultHandler, AuditingAuthorizationResultHandler>();
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// ── Localization: Arabic (default, RTL) and English (LTR), chosen by cookie
builder.Services.AddSingleton<IStringLocalizerFactory, JsonStringLocalizerFactory>();
builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(o =>
{
    // Arabic UI with Gregorian calendar and Latin digits (dates/numbers stay unambiguous in both languages).
    var ar = (CultureInfo)CultureInfo.GetCultureInfo("ar").Clone();
    ar.DateTimeFormat.Calendar = new GregorianCalendar();
    ar.DateTimeFormat.ShortDatePattern = "yyyy-MM-dd";
    ar.NumberFormat.NativeDigits = CultureInfo.InvariantCulture.NumberFormat.NativeDigits;
    ar.NumberFormat.DigitSubstitution = DigitShapes.None;
    var en = (CultureInfo)CultureInfo.GetCultureInfo("en").Clone();
    en.DateTimeFormat.ShortDatePattern = "yyyy-MM-dd";
    var cultures = new[] { ar, en };
    o.DefaultRequestCulture = new RequestCulture(ar, ar);
    o.SupportedCultures = cultures;
    o.SupportedUICultures = cultures;
    o.RequestCultureProviders = new List<IRequestCultureProvider> { new CookieRequestCultureProvider() };
});

builder.Services.AddRazorPages(o =>
    {
        o.Conventions.AllowAnonymousToPage("/Account/Login");
        o.Conventions.AllowAnonymousToPage("/Error");
        o.Conventions.AllowAnonymousToPage("/Status");
        o.Conventions.AllowAnonymousToPage("/Culture");
        // Page-level (not folder-level) so policies do not stack: Audit/Backup must not also require users.manage.
        o.Conventions.AuthorizePage("/Admin/Users", PermissionPolicyProvider.Prefix + "users.manage");
        o.Conventions.AuthorizePage("/Admin/User", PermissionPolicyProvider.Prefix + "users.manage");
        o.Conventions.AuthorizePage("/Admin/Audit", PermissionPolicyProvider.Prefix + "audit.view");
        o.Conventions.AuthorizePage("/Admin/Backup", PermissionPolicyProvider.Prefix + "backup.manage");
    })
    .AddMvcOptions(o => o.Filters.Add<MustChangePasswordFilter>())
    .AddViewLocalization();

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database")
    .AddCheck<DiskSpaceHealthCheck>("disk");

// ── Brute-force protection on the login form (per client IP) in addition to account lockout
var loginPermits = Math.Clamp(builder.Configuration.GetValue("Security:LoginAttemptsPerMinute", 10), 1, 1000);
// Keep Arabic text readable in rendered HTML (still fully HTML-encoded for markup-significant characters).
builder.Services.AddSingleton(System.Text.Encodings.Web.HtmlEncoder.Create(System.Text.Unicode.UnicodeRanges.All));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginPermits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Limits.MaxRequestBodySize = 12 * 1024 * 1024;    // uploads are capped at 10 MB; backup restore raises its own limit
});
if (requireHttps)
    builder.Services.AddHsts(o => { o.MaxAge = TimeSpan.FromDays(365); o.IncludeSubDomains = true; });

var app = builder.Build();

// ── Operational CLI verbs (replace the old .bat workarounds): migrate | backup [--out DIR] | restore FILE | create-admin USER
if (args.Length > 0 && args[0] is "migrate" or "backup" or "restore" or "create-admin")
    return await Cli.RunAsync(app, args);
if (args.Length > 0 && !args[0].StartsWith('-') && !args[0].Contains('=', StringComparison.Ordinal))
{
    Console.Error.WriteLine("usage: Atad.Web [migrate | backup [--out <directory>] | restore <backup.zip> | create-admin <username>]");
    return 2;
}

// ── Plain-HTTP is accepted only on loopback (portable single-PC demo); anything network-facing must use HTTPS.
if (!requireHttps)
{
    var urls = (builder.Configuration["urls"] ?? builder.Configuration["ASPNETCORE_URLS"] ?? "http://localhost:5000").Split(';', StringSplitOptions.RemoveEmptyEntries);
    foreach (var u in urls)
    {
        var host = new Uri(u.Replace("*", "0.0.0.0").Replace("+", "0.0.0.0")).Host;
        if (!(host == "localhost" || (IPAddress.TryParse(host, out var ip) && IPAddress.IsLoopback(ip))))
        {
            Log.Fatal("Security:RequireHttps=false is only allowed on loopback addresses (got {Url}).", u);
            return 2;
        }
    }
}

using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

// Honour forwarded headers from explicit proxy addresses. Managed proxies with dynamic addresses can
// opt in to forwarded HTTPS scheme handling only; do not use that mode unless the proxy overwrites X-Forwarded-Proto.
var trustedProxies = builder.Configuration.GetSection("Security:TrustedProxies").Get<string[]>() ?? [];
if (trustedProxies.Length > 0)
{
    var fwd = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
    fwd.KnownIPNetworks.Clear();
    fwd.KnownProxies.Clear();
    foreach (var ip in trustedProxies) fwd.KnownProxies.Add(System.Net.IPAddress.Parse(ip));
    app.UseForwardedHeaders(fwd);
}
else if (builder.Configuration.GetValue<bool>("Security:TrustForwardedHeaders"))
{
    var fwd = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedProto, ForwardLimit = 1 };
    fwd.KnownIPNetworks.Clear();
    fwd.KnownProxies.Clear();
    app.UseForwardedHeaders(fwd);
}

app.UseExceptionHandler("/Error");
app.UseStatusCodePagesWithReExecute("/Status", "?code={0}");
if (requireHttps)
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseStaticFiles();
app.UseSerilogRequestLogging();
app.UseRouting();
app.UseRequestLocalization();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<DomainExceptionMiddleware>();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    // Minimal, anonymous status for load balancers / monitoring; no internal details are exposed.
    ResponseWriter = (ctx, report) => { ctx.Response.ContentType = "application/json"; return ctx.Response.WriteAsync($"{{\"status\":\"{report.Status}\"}}"); },
}).AllowAnonymous();

app.MapGet("/files/{id:int}", async (int id, AttachmentService files, CancellationToken ct) =>
{
    var (meta, content) = await files.OpenAsync(id, ct);
    return Results.File(content, meta.ContentType, meta.OriginalName, enableRangeProcessing: false);
}).RequireAuthorization(PermissionPolicyProvider.Prefix + "view");

app.MapRazorPages();
app.Run();
return 0;

public partial class Program;

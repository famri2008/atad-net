using System.Security.Claims;
using Atad.Business.Services;
using Atad.DataAccess.Identity;
using Atad.Domain.Abstractions;
using Atad.Domain.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Atad.Web.Infrastructure;

public static class AtadClaims
{
    public const string Role = "atad:role";
    public const string Rank = "atad:rank";
    public const string MustChangePassword = "atad:mcp";
}

/// <summary>Adds role code, rank and the must-change-password flag to the auth cookie principal.</summary>
public sealed class AtadClaimsFactory(UserManager<AtadUser> users, RoleManager<IdentityRole<int>> roles, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AtadUser, IdentityRole<int>>(users, roles, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AtadUser user)
    {
        var id = await base.GenerateClaimsAsync(user);
        id.AddClaim(new Claim(AtadClaims.Role, user.RoleCode));
        if (!string.IsNullOrEmpty(user.Rank)) id.AddClaim(new Claim(AtadClaims.Rank, user.Rank));
        if (user.MustChangePassword) id.AddClaim(new Claim(AtadClaims.MustChangePassword, "1"));
        return id;
    }
}

/// <summary>ICurrentUser backed by the HTTP context (or "system" outside a request, e.g. CLI verbs).</summary>
public sealed class HttpCurrentUser(IHttpContextAccessor http) : ICurrentUser
{
    private ClaimsPrincipal? P => http.HttpContext?.User;
    public bool IsAuthenticated => P?.Identity?.IsAuthenticated == true;
    public int UserId => int.TryParse(P?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    public string UserName => P?.Identity?.Name ?? "system";
    public string Role => P?.FindFirstValue(AtadClaims.Role) ?? "";
    public string? IpAddress => http.HttpContext?.Connection.RemoteIpAddress?.ToString();
    public bool Has(string permission) => IsAuthenticated && Permissions.RoleHas(Role, permission);
}

/// <summary>Requirement "the caller's role grants permission X". Unknown roles/permissions fail closed.</summary>
public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

public sealed class PermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated == true && Permissions.RoleHas(context.User.FindFirstValue(AtadClaims.Role), requirement.Permission))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

/// <summary>Builds "perm:xyz" policies on demand so pages can declare [Authorize(Policy = "perm:doc.create")].</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public const string Prefix = "perm:";

    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(Prefix, StringComparison.Ordinal))
        {
            var perm = policyName[Prefix.Length..];
            if (!Permissions.All.Contains(perm)) return null;     // typo in a policy name → startup/runtime failure, never silent allow
            return new AuthorizationPolicyBuilder().RequireAuthenticatedUser().AddRequirements(new PermissionRequirement(perm)).Build();
        }
        return await base.GetPolicyAsync(policyName);
    }
}

/// <summary>Audits every authorization denial (403) for authenticated users.</summary>
public sealed class AuditingAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Forbidden)
        {
            var audit = context.RequestServices.GetRequiredService<AuditService>();
            await audit.LogAsync("AUTH.DENIED", "Endpoint", null, Trim(context.Request.Path.Value));
        }
        await _default.HandleAsync(next, context, policy, result);
    }

    private static string? Trim(string? s) => s is { Length: > 200 } ? s[..200] : s;
}

/// <summary>Defense-in-depth response headers (strict CSP: no inline script/style, no framing).</summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    private const string Csp =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; connect-src 'self'; " +
        "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext ctx)
    {
        ctx.Response.OnStarting(() =>
        {
            var h = ctx.Response.Headers;
            h.ContentSecurityPolicy = Csp;
            h.XContentTypeOptions = "nosniff";
            h.XFrameOptions = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            h["Cross-Origin-Opener-Policy"] = "same-origin";
            h["Cross-Origin-Resource-Policy"] = "same-origin";
            if (!ctx.Request.Path.StartsWithSegments("/lib") && !ctx.Request.Path.StartsWithSegments("/css") && !ctx.Request.Path.StartsWithSegments("/js"))
                h.CacheControl = "no-store";
            h.Remove("Server");
            h.Remove("X-Powered-By");
            return Task.CompletedTask;
        });
        return next(ctx);
    }
}

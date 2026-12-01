using System.ComponentModel.DataAnnotations;
using Atad.Business.Common;
using Atad.DataAccess.Identity;
using Atad.DataAccess.Seed;
using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Security;
using Microsoft.AspNetCore.Identity;

namespace Atad.Business.Services;

public sealed class UserInput
{
    /// <summary>Account code (no personal names), e.g. bn11.officer.</summary>
    [Required, RegularExpression(@"^[a-z0-9][a-z0-9._-]{2,39}$", ErrorMessage = "USERNAME_FORMAT")] public string UserName { get; set; } = "";
    [StringLength(40)] public string? Rank { get; set; }
    [StringLength(120)] public string? Position { get; set; }
    [Required] public string Role { get; set; } = Roles.Viewer;
    public int? HomeUnitId { get; set; }
}

public sealed record UserRow(int Id, string UserName, string? Rank, string? Position, string Role, int? HomeUnitId, bool Active, bool LockedOut, bool MustChangePassword, DateTime? LastLoginAt);

/// <summary>Account administration (ADMIN). Every change is audited; passwords are hashed by ASP.NET Core Identity (PBKDF2).</summary>
public sealed class UserService(
    UserManager<AtadUser> users, IOrganizationRepository org, IUnitOfWork uow, ICurrentUser user, IClock clock,
    AuditService audit)
{
    public List<UserRow> List()
    {
        Guard.Require(user, Permissions.UsersManage);
        var now = DateTimeOffset.UtcNow;
        return users.Users.OrderBy(u => u.UserName).ToList()
            .Select(u => new UserRow(u.Id, u.UserName!, u.Rank, u.Position, u.RoleCode, u.HomeUnitId, u.Active, u.LockoutEnd > now, u.MustChangePassword, u.LastLoginAt))
            .ToList();
    }

    public async Task<AtadUser> GetAsync(int id)
    {
        Guard.Require(user, Permissions.UsersManage);
        return await users.FindByIdAsync(id.ToString()) ?? throw DomainException.NotFound("user");
    }

    /// <summary>Creates an account with a one-time random password (returned once, never stored in clear).</summary>
    public async Task<(AtadUser User, string TemporaryPassword)> CreateAsync(UserInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.UsersManage);
        Guard.Valid(input);
        if (!Roles.All.Contains(input.Role)) throw new DomainException("ROLE_INVALID");
        if (await users.FindByNameAsync(input.UserName) is not null) throw DomainException.Conflict("USERNAME_DUPLICATE");
        if (input.HomeUnitId is { } hu && (await org.UnitsAsync(ct)).All(u => u.Id != hu)) throw DomainException.NotFound("unit");
        var pwd = DatabaseInitializer.Generate();
        var u = new AtadUser
        {
            UserName = input.UserName, Rank = Blank(input.Rank), Position = Blank(input.Position), RoleCode = input.Role,
            HomeUnitId = input.HomeUnitId, MustChangePassword = true, CreatedAt = clock.UtcNow, LockoutEnabled = true, EmailConfirmed = true,
        };
        Check(await users.CreateAsync(u, pwd));
        Check(await users.AddToRoleAsync(u, input.Role));
        if (input.HomeUnitId is { } unit)
        {
            await org.ReplaceGrantsAsync(u.Id, new[] { new UnitGrant { UnitId = unit, IncludeChildren = true } }, ct);
            await uow.SaveChangesAsync(ct);
        }
        await audit.LogAsync("USER.CREATE", "User", u.UserName, $"role={u.RoleCode}", ct: ct);
        return (u, pwd);
    }

    public async Task UpdateAsync(int id, UserInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.UsersManage);
        Guard.Valid(input);
        if (!Roles.All.Contains(input.Role)) throw new DomainException("ROLE_INVALID");
        var u = await GetAsync(id);
        if (u.Id == user.UserId && input.Role != Roles.Admin) throw new DomainException("CANNOT_DEMOTE_SELF");
        var oldRole = u.RoleCode;
        u.Rank = Blank(input.Rank); u.Position = Blank(input.Position); u.HomeUnitId = input.HomeUnitId;
        if (oldRole != input.Role)
        {
            Check(await users.RemoveFromRolesAsync(u, await users.GetRolesAsync(u)));
            Check(await users.AddToRoleAsync(u, input.Role));
            u.RoleCode = input.Role;
            await users.UpdateSecurityStampAsync(u);    // forces re-login so new permissions apply immediately
        }
        Check(await users.UpdateAsync(u));
        await audit.LogAsync("USER.UPDATE", "User", u.UserName, oldRole != input.Role ? $"role {oldRole}->{input.Role}" : null, ct: ct);
    }

    public async Task<string> ResetPasswordAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.UsersManage);
        var u = await GetAsync(id);
        var pwd = DatabaseInitializer.Generate();
        var token = await users.GeneratePasswordResetTokenAsync(u);
        Check(await users.ResetPasswordAsync(u, token, pwd));
        u.MustChangePassword = true;
        Check(await users.UpdateAsync(u));
        await users.UpdateSecurityStampAsync(u);
        await audit.LogAsync("USER.RESET_PASSWORD", "User", u.UserName, ct: ct);
        return pwd;
    }

    public async Task SetActiveAsync(int id, bool active, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.UsersManage);
        var u = await GetAsync(id);
        if (u.Id == user.UserId) throw new DomainException("CANNOT_DISABLE_SELF");
        u.Active = active;
        u.LockoutEnd = active ? null : DateTimeOffset.MaxValue;
        Check(await users.UpdateAsync(u));
        await users.UpdateSecurityStampAsync(u);
        await audit.LogAsync(active ? "USER.ENABLE" : "USER.DISABLE", "User", u.UserName, ct: ct);
    }

    public async Task<List<UnitGrant>> GrantsAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.UsersManage);
        return await org.GrantsAsync(id, ct);
    }

    public async Task SetGrantsAsync(int id, IEnumerable<(int UnitId, bool IncludeChildren)> grants, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.UsersManage);
        var u = await GetAsync(id);
        var units = (await org.UnitsAsync(ct)).Select(x => x.Id).ToHashSet();
        var list = grants.DistinctBy(g => g.UnitId).ToList();
        if (list.Any(g => !units.Contains(g.UnitId))) throw DomainException.NotFound("unit");
        await org.ReplaceGrantsAsync(u.Id, list.Select(g => new UnitGrant { UnitId = g.UnitId, IncludeChildren = g.IncludeChildren }), ct);
        await uow.SaveChangesAsync(ct);
        await audit.LogAsync("USER.GRANTS", "User", u.UserName, string.Join(",", list.Select(g => $"{g.UnitId}{(g.IncludeChildren ? "+" : "")}")), ct: ct);
    }

    /// <summary>Self-service password change (any authenticated user).</summary>
    public async Task ChangeOwnPasswordAsync(string current, string next, CancellationToken ct = default)
    {
        if (!user.IsAuthenticated) throw DomainException.Forbidden("UNAUTHENTICATED");
        var u = await users.FindByIdAsync(user.UserId.ToString()) ?? throw DomainException.NotFound("user");
        var res = await users.ChangePasswordAsync(u, current, next);
        if (!res.Succeeded)
        {
            await audit.LogAsync("AUTH.PASSWORD_CHANGE_FAILED", "User", u.UserName, ct: ct);
            throw new ValidationFailedException(new Dictionary<string, string[]> { ["NewPassword"] = res.Errors.Select(e => e.Code).ToArray() });
        }
        u.MustChangePassword = false;
        Check(await users.UpdateAsync(u));
        await audit.LogAsync("AUTH.PASSWORD_CHANGED", "User", u.UserName, ct: ct);
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Check(IdentityResult r)
    {
        if (!r.Succeeded) throw new ValidationFailedException(new Dictionary<string, string[]> { [""] = r.Errors.Select(e => e.Code).ToArray() });
    }
}

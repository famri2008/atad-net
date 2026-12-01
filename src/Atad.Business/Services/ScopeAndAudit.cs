using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Security;

namespace Atad.Business.Services;

/// <summary>
/// Data scope (top-down visibility): a user sees the units granted to them and, when IncludeChildren,
/// every descendant unit; warehouses are in scope through their owning unit. ADMIN sees everything.
/// Fail-closed: no grants → no data.
/// </summary>
public sealed class ScopeService(ICurrentUser user, IOrganizationRepository org)
{
    private HashSet<int>? _units;
    private HashSet<int>? _warehouses;
    private List<Unit>? _allUnits;
    private List<Warehouse>? _allWarehouses;

    public async Task<IReadOnlyList<Unit>> AllUnitsAsync(CancellationToken ct = default) => _allUnits ??= await org.UnitsAsync(ct);
    public async Task<IReadOnlyList<Warehouse>> AllWarehousesAsync(CancellationToken ct = default) => _allWarehouses ??= await org.WarehousesAsync(ct);

    public async Task<IReadOnlySet<int>> UnitIdsAsync(CancellationToken ct = default)
    {
        if (_units is not null) return _units;
        var all = await AllUnitsAsync(ct);
        if (!user.IsAuthenticated) return _units = new();
        if (user.Role == Roles.Admin) return _units = all.Select(u => u.Id).ToHashSet();

        var children = all.Where(u => u.ParentId is not null).ToLookup(u => u.ParentId!.Value);
        var set = new HashSet<int>();
        foreach (var g in await org.GrantsAsync(user.UserId, ct))
        {
            set.Add(g.UnitId);
            if (!g.IncludeChildren) continue;
            var stack = new Stack<int>(new[] { g.UnitId });
            while (stack.Count > 0)
                foreach (var c in children[stack.Pop()])
                    if (set.Add(c.Id)) stack.Push(c.Id);
        }
        return _units = set;
    }

    public async Task<IReadOnlySet<int>> WarehouseIdsAsync(CancellationToken ct = default)
    {
        if (_warehouses is not null) return _warehouses;
        var units = await UnitIdsAsync(ct);
        return _warehouses = (await AllWarehousesAsync(ct)).Where(w => units.Contains(w.UnitId)).Select(w => w.Id).ToHashSet();
    }

    public async Task<IReadOnlyList<Warehouse>> WarehousesAsync(CancellationToken ct = default)
    {
        var ids = await WarehouseIdsAsync(ct);
        return (await AllWarehousesAsync(ct)).Where(w => ids.Contains(w.Id) && w.Active).ToList();
    }

    /// <summary>Throws 403 (OUT_OF_SCOPE) unless the warehouse is inside the caller's scope.</summary>
    public async Task EnsureWarehouseAsync(int warehouseId, CancellationToken ct = default)
    {
        if (!(await WarehouseIdsAsync(ct)).Contains(warehouseId)) throw DomainException.Forbidden("OUT_OF_SCOPE");
    }
}

/// <summary>Explicit security/business events (logins, denials, approvals, backup/restore). Data mutations are also captured automatically by the EF interceptor.</summary>
public sealed class AuditService(IAuditRepository repo, IUnitOfWork uow, ICurrentUser user, IClock clock)
{
    public async Task LogAsync(string action, string entity, string? entityId = null, string? details = null, string? userName = null, CancellationToken ct = default)
    {
        await repo.AddAsync(new AuditEntry
        {
            At = clock.UtcNow,
            UserName = userName ?? (user.IsAuthenticated ? user.UserName : "anonymous"),
            Action = action, Entity = entity, EntityId = entityId,
            Details = details is { Length: > 1000 } ? details[..1000] : details,
            IpAddress = user.IpAddress,
        }, ct);
        await uow.SaveChangesAsync(ct);
    }

    public Task<PagedResult<AuditEntry>> SearchAsync(AuditQuery q, CancellationToken ct = default)
    {
        Common.Guard.Require(user, Permissions.AuditView);
        return repo.SearchAsync(q, ct);
    }
}

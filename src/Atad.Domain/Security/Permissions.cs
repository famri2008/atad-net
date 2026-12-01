namespace Atad.Domain.Security;

/// <summary>Role codes (single role per account, as in the reference build).</summary>
public static class Roles
{
    public const string Admin = "ADMIN";
    public const string Commander = "COMMANDER";
    public const string SupplyOfficer = "SUPPLY_OFFICER";
    public const string Storekeeper = "STOREKEEPER";
    public const string Cataloger = "CATALOGER";
    public const string Viewer = "VIEWER";

    public static readonly string[] All = { Admin, Commander, SupplyOfficer, Storekeeper, Cataloger, Viewer };
}

/// <summary>Fine-grained permissions; every protected page / service call is checked against these.</summary>
public static class Permissions
{
    public const string View = "view";
    public const string Catalog = "catalog";
    public const string DocCreate = "doc.create";
    public const string Receive = "receive";
    public const string Approve = "approve";
    public const string ReqCreate = "req.create";
    public const string ReqApprove = "req.approve";
    public const string ReqFulfill = "req.fulfill";
    public const string AssetManage = "asset.manage";
    public const string OrgManage = "org.manage";
    public const string UsersManage = "users.manage";
    public const string AuditView = "audit.view";
    public const string BackupManage = "backup.manage";

    public static readonly string[] All =
    {
        View, Catalog, DocCreate, Receive, Approve, ReqCreate, ReqApprove, ReqFulfill,
        AssetManage, OrgManage, UsersManage, AuditView, BackupManage
    };

    private static readonly Dictionary<string, HashSet<string>> Map = new()
    {
        [Roles.Admin] = new(All),
        [Roles.Commander] = new() { View, Approve, ReqCreate, ReqApprove, AuditView },
        [Roles.SupplyOfficer] = new() { View, AssetManage, DocCreate, Approve, ReqCreate, ReqApprove, ReqFulfill, Receive },
        [Roles.Storekeeper] = new() { View, AssetManage, DocCreate, ReqCreate, Receive },
        [Roles.Cataloger] = new() { View, Catalog },
        [Roles.Viewer] = new() { View },
    };

    /// <summary>Fail-closed: unknown roles or permissions are denied.</summary>
    public static bool RoleHas(string? role, string permission)
        => role is not null && Map.TryGetValue(role, out var set) && set.Contains(permission);

    public static IReadOnlyCollection<string> ForRole(string role)
        => Map.TryGetValue(role, out var set) ? set : Array.Empty<string>();
}

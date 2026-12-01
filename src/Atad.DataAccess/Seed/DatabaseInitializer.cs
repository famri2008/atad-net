using System.Security.Cryptography;
using System.Text.Json;
using Atad.DataAccess.Identity;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Domain.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atad.DataAccess.Seed;

/// <summary>Section "Seed". Passwords are never stored in source; supply them via env vars / user secrets or let the app generate them.</summary>
public sealed class SeedOptions
{
    public const string Section = "Seed";
    /// <summary>Load the demonstration formation, catalogue, stock and accounts (clearly labelled demo, non-official).</summary>
    public bool DemoData { get; set; }
    /// <summary>Initial password for "admin". If empty a random one is generated and written to data/initial-credentials.txt.</summary>
    public string? AdminPassword { get; set; }
    /// <summary>Shared initial password for demo accounts. If empty a random one is generated.</summary>
    public string? DemoPassword { get; set; }
}

/// <summary>Applies migrations, reference data, the bootstrap administrator and (optionally) demo data. Idempotent.</summary>
public sealed class DatabaseInitializer(
    AtadDbContext db, UserManager<AtadUser> users, RoleManager<IdentityRole<int>> roles,
    IOptions<SeedOptions> seed, StorageOptions storage, IClock clock, ILogger<DatabaseInitializer> log)
{
    private readonly List<string> _credentialLines = new();

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await db.Database.MigrateAsync(ct);

        foreach (var r in Roles.All)
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole<int>(r));

        if (!await db.ShelfLifeCodes.AnyAsync(ct))
        {
            var refData = Load("reference-data.json");
            foreach (var c in refData.GetProperty("shelfLifeCodes").EnumerateArray())
                db.ShelfLifeCodes.Add(new ShelfLifeCode { Code = S(c, "code")!, Type = S(c, "type")!, Months = I(c, "months"), Receipt85 = S(c, "receipt85") });
            await db.SaveChangesAsync(ct);
        }

        if (!await users.Users.AnyAsync(ct))
        {
            var pwd = string.IsNullOrWhiteSpace(seed.Value.AdminPassword) ? Generate() : seed.Value.AdminPassword!;
            await CreateUser("admin", Roles.Admin, null, null, null, pwd, mustChange: true);
            if (string.IsNullOrWhiteSpace(seed.Value.AdminPassword)) _credentialLines.Add($"admin : {pwd}");
            log.LogWarning("Bootstrap administrator 'admin' created; password change is required at first sign-in.");
        }

        if (seed.Value.DemoData && !await db.Units.AnyAsync(ct))
            await SeedDemoAsync(ct);

        if (_credentialLines.Count > 0)
        {
            var file = Path.Combine(storage.DataDirectory, "initial-credentials.txt");
            await File.WriteAllLinesAsync(file, new[]
            {
                "ATAD — initial credentials (DEMO / NON-OFFICIAL). Delete this file after first sign-in.",
                "عتاد — كلمات المرور الأولية (تجريبي / غير رسمي). احذف هذا الملف بعد أول دخول.", ""
            }.Concat(_credentialLines), ct);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            log.LogWarning("Initial passwords were generated and written to {File}. Delete the file after first sign-in.", file);
        }
    }

    private async Task SeedDemoAsync(CancellationToken ct)
    {
        log.LogInformation("Seeding demonstration data (non-official).");
        var d = Load("demo-data.json");
        var shift = clock.Today.DayNumber - DateOnly.ParseExact(d.GetProperty("baseDate").GetString()![..10], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture).DayNumber;
        DateOnly? Dt(JsonElement e, string n) => S(e, n) is { Length: >= 10 } s ? DateOnly.ParseExact(s[..10], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture).AddDays(shift) : null;

        var unitMap = new Dictionary<int, Unit>();
        foreach (var u in d.GetProperty("units").EnumerateArray())
            unitMap[I(u, "id")!.Value] = new Unit { Code = S(u, "code")!, NameAr = S(u, "name_ar")!, NameEn = S(u, "name_en") ?? "", Echelon = S(u, "echelon") ?? "", Dodaac = S(u, "dodaac"), Uic = S(u, "uic"), Active = I(u, "active") != 0 };
        foreach (var u in d.GetProperty("units").EnumerateArray())
            if (I(u, "parent_id") is { } p) unitMap[I(u, "id")!.Value].Parent = unitMap[p];
        db.Units.AddRange(unitMap.Values);

        var whMap = new Dictionary<int, Warehouse>();
        foreach (var w in d.GetProperty("warehouses").EnumerateArray())
            whMap[I(w, "id")!.Value] = new Warehouse { Code = S(w, "code")!, NameAr = S(w, "name_ar")!, NameEn = S(w, "name_en") ?? "", Unit = unitMap[I(w, "unit_id")!.Value], Level = S(w, "level") ?? "MAIN", Kind = S(w, "kind") ?? "MIXED", Dodaac = S(w, "dodaac"), Active = I(w, "active") != 0 };
        foreach (var w in d.GetProperty("warehouses").EnumerateArray())
            if (I(w, "supplier_wh_id") is { } s && whMap.TryGetValue(s, out var sw)) whMap[I(w, "id")!.Value].SupplierWarehouse = sw;
        db.Warehouses.AddRange(whMap.Values);

        var locMap = new Dictionary<int, Location>();
        foreach (var l in d.GetProperty("locations").EnumerateArray())
            locMap[I(l, "id")!.Value] = new Location { Warehouse = whMap[I(l, "wh_id")!.Value], Code = S(l, "code")!, Type = S(l, "loc_type") ?? "BIN", MaxNetExplosiveKg = F(l, "max_new_kg"), AllowedHazardDivisions = S(l, "allowed_hd"), SecurityLevel = S(l, "security_level") };
        db.Locations.AddRange(locMap.Values);

        var itemMap = new Dictionary<int, Item>();
        foreach (var i in d.GetProperty("items").EnumerateArray())
            itemMap[I(i, "id")!.Value] = new Item
            {
                Fsc = S(i, "fsc")!, Niin = S(i, "niin")!, NameAr = S(i, "name_ar")!, NameEn = S(i, "name_en") ?? "", UnitOfIssue = S(i, "ui") ?? "EA",
                UnitPrice = (decimal)(F(i, "unit_price") ?? 0), SupplyClass = S(i, "supply_class") ?? "II", Category = S(i, "category") ?? "GENERAL",
                Dodic = S(i, "dodic"), HazardDivision = S(i, "hc_div"), CompatibilityGroup = S(i, "cg"), UnNumber = S(i, "un_no"), NetExplosiveKg = F(i, "new_kg"),
                Ciic = S(i, "ciic"), Demil = S(i, "demil"), ShelfLifeCode = S(i, "slc"), ShelfLifeMonths = I(i, "shelf_months"),
                LotControlled = I(i, "lot_ctrl") == 1, SerialControlled = I(i, "serial_ctrl") == 1, Hmic = S(i, "hmic"), PartNumber = S(i, "part_no"), Cage = S(i, "cage"),
                CalibrationRequired = I(i, "calib_req") == 1, CalibrationMonths = I(i, "calib_months"), CalibrationStandard = S(i, "calib_std"),
            };
        db.Items.AddRange(itemMap.Values);

        foreach (var s in d.GetProperty("stock").EnumerateArray())
        {
            if (I(s, "location_id") is not { } li || !locMap.TryGetValue(li, out var loc)) continue;
            db.StockBalances.Add(new StockBalance
            {
                Warehouse = whMap[I(s, "wh_id")!.Value], Location = loc, Item = itemMap[I(s, "item_id")!.Value],
                LotNo = S(s, "lot_no") ?? "", SerialNo = S(s, "serial_no") ?? "", Condition = S(s, "cond") ?? "A",
                Quantity = (decimal)(F(s, "qty") ?? 0), Expiry = Dt(s, "expiry"), ManufacturedOn = Dt(s, "mfg_date"),
            });
        }

        var assetMap = new Dictionary<string, Asset>();
        foreach (var a in d.GetProperty("assets").EnumerateArray())
        {
            if (I(a, "item_id") is not { } ai || !itemMap.ContainsKey(ai) || I(a, "wh_id") is not { } aw || !whMap.ContainsKey(aw)) continue;
            var asset = new Asset
            {
                AssetNo = S(a, "asset_no")!, Item = itemMap[I(a, "item_id")!.Value], SerialNo = S(a, "serial_no") ?? "",
                Warehouse = whMap[I(a, "wh_id")!.Value], Status = S(a, "status") ?? "IN_STOCK", Condition = S(a, "cond") ?? "A",
                HolderUnit = I(a, "holder_unit_id") is { } h ? unitMap.GetValueOrDefault(h) : null,
            };
            assetMap[asset.AssetNo] = asset;
            db.Assets.Add(asset);
        }
        foreach (var r in d.GetProperty("cal_records").EnumerateArray())
            if (assetMap.TryGetValue(S(r, "asset_no")!, out var asset))
                db.CalibrationRecords.Add(new CalibrationRecord
                {
                    Asset = asset, CalibratedOn = Dt(r, "last_cal")!.Value, NextDue = Dt(r, "next_due")!.Value, CertificateNo = S(r, "cert_no"),
                    Lab = S(r, "lab"), Result = S(r, "result") == "FAIL" ? CalibrationResult.Fail : S(r, "result") == "LIMITED" ? CalibrationResult.Limited : CalibrationResult.Pass,
                    RecordedBy = "system", CreatedAt = clock.UtcNow,
                });
        await db.SaveChangesAsync(ct);

        // Demo accounts: username code + rank + position only (no personal names).
        var pwd = string.IsNullOrWhiteSpace(seed.Value.DemoPassword) ? Generate() : seed.Value.DemoPassword!;
        int U(string code) => unitMap.Values.First(u => u.Code == code).Id;
        var demo = new (string User, string Role, string? Rank, string? Position, string? Unit)[]
        {
            ("commander", Roles.Commander, "عميد", "قائد الإمداد والتموين", "HQ-LOG"),
            ("depot.officer", Roles.SupplyOfficer, "رائد", "ضابط تموين المستودع المركزي", "DEP-01"),
            ("depot.inspector", Roles.SupplyOfficer, "ملازم أول", "ضابط فحص واستلام", "DEP-01"),
            ("asp.keeper", Roles.Storekeeper, "رقيب", "أمين مستودع الذخيرة", "DEP-01"),
            ("bn11.officer", Roles.SupplyOfficer, "نقيب", "ضابط تموين الكتيبة", "BN-11"),
            ("bn11.keeper", Roles.Storekeeper, "رقيب أول", "أمين مستودع الكتيبة", "BN-11"),
            ("co111.keeper", Roles.Storekeeper, "عريف", "أمين مخزن السرية", "CO-111"),
            ("cataloger", Roles.Cataloger, null, "مسؤول الفهرسة", null),
            ("viewer", Roles.Viewer, null, "مطّلع", "HQ-LOG"),
        };
        foreach (var x in demo)
        {
            var u = await CreateUser(x.User, x.Role, x.Rank, x.Position, x.Unit is null ? null : U(x.Unit), pwd, mustChange: false);
            if (x.Unit is not null) db.UnitGrants.Add(new UnitGrant { UserId = u.Id, UnitId = U(x.Unit), IncludeChildren = true });
        }
        await db.SaveChangesAsync(ct);
        if (string.IsNullOrWhiteSpace(seed.Value.DemoPassword))
            _credentialLines.Add($"demo accounts ({string.Join(", ", demo.Select(x => x.User))}) : {pwd}");
    }

    private async Task<AtadUser> CreateUser(string userName, string role, string? rank, string? position, int? unitId, string password, bool mustChange)
    {
        var u = new AtadUser
        {
            UserName = userName, RoleCode = role, Rank = rank, Position = position, HomeUnitId = unitId,
            MustChangePassword = mustChange, CreatedAt = clock.UtcNow, EmailConfirmed = true, LockoutEnabled = true,
        };
        var res = await users.CreateAsync(u, password);
        if (!res.Succeeded) throw new InvalidOperationException("Seed user creation failed: " + string.Join("; ", res.Errors.Select(e => e.Code)));
        await users.AddToRoleAsync(u, role);
        return u;
    }

    /// <summary>Random password that satisfies the policy (upper, lower, digit, symbol, length 16).</summary>
    public static string Generate()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnpqrstuvwxyz", digit = "23456789", sym = "!@#$%*-_+=";
        var all = upper + lower + digit + sym;
        var chars = new List<char> { Pick(upper), Pick(lower), Pick(digit), Pick(sym) };
        while (chars.Count < 16) chars.Add(Pick(all));
        return new string(chars.OrderBy(_ => RandomNumberGenerator.GetInt32(int.MaxValue)).ToArray());
        static char Pick(string s) => s[RandomNumberGenerator.GetInt32(s.Length)];
    }

    private static JsonElement Load(string name)
    {
        var asm = typeof(DatabaseInitializer).Assembly;
        var res = asm.GetManifestResourceNames().Single(n => n.EndsWith(name, StringComparison.Ordinal));
        using var s = asm.GetManifestResourceStream(res)!;
        return JsonDocument.Parse(s).RootElement.Clone();
    }

    private static string? S(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
    private static int? I(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : null;
    private static double? F(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}

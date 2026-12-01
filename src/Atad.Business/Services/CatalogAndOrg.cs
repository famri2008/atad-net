using System.ComponentModel.DataAnnotations;
using Atad.Business.Common;
using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Security;

namespace Atad.Business.Services;

public sealed class ItemInput
{
    public int? Id { get; set; }
    [Required, RegularExpression(@"^\d{4}$", ErrorMessage = "FSC_FORMAT")] public string Fsc { get; set; } = "";
    [Required, RegularExpression(@"^\d{9}$", ErrorMessage = "NIIN_FORMAT")] public string Niin { get; set; } = "";
    [Required, StringLength(250, MinimumLength = 2)] public string NameAr { get; set; } = "";
    [StringLength(250)] public string? NameEn { get; set; }
    [Required, RegularExpression(@"^[A-Z]{2}$", ErrorMessage = "UI_FORMAT")] public string UnitOfIssue { get; set; } = "EA";
    [Range(0, 100_000_000)] public decimal UnitPrice { get; set; }
    [Required, RegularExpression(@"^(I|II|III|IV|V|VI|VII|VIII|IX|X)$", ErrorMessage = "CLASS_FORMAT")] public string SupplyClass { get; set; } = "II";
    [Required, RegularExpression(@"^[A-Z_]{2,20}$")] public string Category { get; set; } = "GENERAL";
    [RegularExpression(@"^[A-Z0-9]{4}$", ErrorMessage = "DODIC_FORMAT")] public string? Dodic { get; set; }
    [RegularExpression(@"^1\.[1-6]$", ErrorMessage = "HD_FORMAT")] public string? HazardDivision { get; set; }
    [RegularExpression(@"^[A-HJKLNS]$")] public string? CompatibilityGroup { get; set; }
    [RegularExpression(@"^UN\d{4}$")] public string? UnNumber { get; set; }
    [Range(0, 100000)] public double? NetExplosiveKg { get; set; }
    [RegularExpression(@"^[A-Z0-9]$")] public string? Ciic { get; set; }
    [RegularExpression(@"^[A-GPQ]$")] public string? Demil { get; set; }
    [RegularExpression(@"^[0-9A-Z]$")] public string? ShelfLifeCode { get; set; }
    [Range(0, 600)] public int? ShelfLifeMonths { get; set; }
    public bool LotControlled { get; set; }
    public bool SerialControlled { get; set; }
    public bool CalibrationRequired { get; set; }
    [Range(1, 120)] public int? CalibrationMonths { get; set; }
    [StringLength(120)] public string? CalibrationStandard { get; set; }
}

/// <summary>Catalogue management (NSN items with ammunition, shelf-life and calibration attributes).</summary>
public sealed class CatalogService(ICatalogRepository repo, IUnitOfWork uow, ICurrentUser user)
{
    public Task<PagedResult<Item>> SearchAsync(ItemQuery q, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        return repo.SearchAsync(q, ct);
    }

    public async Task<Item> GetAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        return await repo.GetAsync(id, ct) ?? throw DomainException.NotFound("item");
    }

    public Task<List<Item>> ListActiveAsync(CancellationToken ct = default) { Guard.Require(user, Permissions.View); return repo.ListActiveAsync(ct); }
    public Task<List<ShelfLifeCode>> ShelfLifeCodesAsync(CancellationToken ct = default) => repo.ShelfLifeCodesAsync(ct);

    public async Task<Item> SaveAsync(ItemInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.Catalog);
        Guard.Valid(input);
        if (input.CalibrationRequired && input.CalibrationMonths is null) throw new DomainException("CALIB_MONTHS_REQUIRED");
        if (input.SupplyClass == "V" && input.Category != "AMMO") throw new DomainException("CLASS_V_MUST_BE_AMMO");
        if (!string.IsNullOrEmpty(input.ShelfLifeCode) && input.ShelfLifeCode != "0")
        {
            var codes = await repo.ShelfLifeCodesAsync(ct);
            var code = codes.FirstOrDefault(c => c.Code == input.ShelfLifeCode) ?? throw new DomainException("SL_BAD_CODE");
            input.ShelfLifeMonths ??= code.Months;
            if (input.ShelfLifeMonths is null or 0) throw new DomainException("SL_MONTHS_REQUIRED");
        }
        if (await repo.NiinExistsAsync(input.Niin, input.Id, ct)) throw DomainException.Conflict("NIIN_DUPLICATE");

        var item = input.Id is { } id ? await repo.GetAsync(id, ct) ?? throw DomainException.NotFound("item") : new Item();
        item.Fsc = input.Fsc; item.Niin = input.Niin; item.NameAr = input.NameAr.Trim(); item.NameEn = input.NameEn?.Trim() ?? "";
        item.UnitOfIssue = input.UnitOfIssue; item.UnitPrice = input.UnitPrice; item.SupplyClass = input.SupplyClass; item.Category = input.Category;
        item.Dodic = input.Dodic; item.HazardDivision = input.HazardDivision; item.CompatibilityGroup = input.CompatibilityGroup;
        item.UnNumber = input.UnNumber; item.NetExplosiveKg = input.NetExplosiveKg; item.Ciic = input.Ciic; item.Demil = input.Demil;
        item.ShelfLifeCode = input.ShelfLifeCode; item.ShelfLifeMonths = input.ShelfLifeMonths;
        item.LotControlled = input.LotControlled || input.Category == "AMMO"; item.SerialControlled = input.SerialControlled;
        item.CalibrationRequired = input.CalibrationRequired; item.CalibrationMonths = input.CalibrationRequired ? input.CalibrationMonths : null;
        item.CalibrationStandard = input.CalibrationStandard;
        if (input.Id is null) await repo.AddAsync(item, ct);
        await uow.SaveChangesAsync(ct);
        return item;
    }
}

public sealed class UnitInput
{
    [Required, RegularExpression(@"^[A-Z0-9][A-Z0-9-]{1,29}$", ErrorMessage = "CODE_FORMAT")] public string Code { get; set; } = "";
    [Required, StringLength(200, MinimumLength = 2)] public string NameAr { get; set; } = "";
    [StringLength(200)] public string? NameEn { get; set; }
    [Required, RegularExpression(@"^[A-Z_]{3,30}$")] public string Echelon { get; set; } = "COMPANY";
    public int? ParentId { get; set; }
    [RegularExpression(@"^[A-Z0-9]{6}$", ErrorMessage = "DODAAC_FORMAT")] public string? Dodaac { get; set; }
}

public sealed class LocationInput
{
    [Range(1, int.MaxValue)] public int WarehouseId { get; set; }
    [Required, RegularExpression(@"^[A-Z0-9][A-Z0-9-]{0,39}$", ErrorMessage = "CODE_FORMAT")] public string Code { get; set; } = "";
    [Required, RegularExpression(@"^[A-Z_]{2,20}$")] public string Type { get; set; } = "BIN";
    [Range(0, 1_000_000)] public double? MaxNetExplosiveKg { get; set; }
}

/// <summary>Formation tree, warehouses and locations.</summary>
public sealed class OrganizationService(IOrganizationRepository repo, ScopeService scope, IUnitOfWork uow, ICurrentUser user)
{
    public async Task<IReadOnlyList<Unit>> VisibleUnitsAsync(CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var ids = await scope.UnitIdsAsync(ct);
        return (await scope.AllUnitsAsync(ct)).Where(u => ids.Contains(u.Id)).ToList();
    }

    public async Task<IReadOnlyList<Warehouse>> VisibleWarehousesAsync(CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        return await scope.WarehousesAsync(ct);
    }

    public Task<IReadOnlyList<Unit>> AllUnitsAsync(CancellationToken ct = default) { Guard.Require(user, Permissions.View); return scope.AllUnitsAsync(ct); }
    public Task<IReadOnlyList<Warehouse>> AllWarehousesAsync(CancellationToken ct = default) { Guard.Require(user, Permissions.View); return scope.AllWarehousesAsync(ct); }

    public async Task<List<Location>> LocationsAsync(int warehouseId, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        await scope.EnsureWarehouseAsync(warehouseId, ct);
        return await repo.LocationsAsync(warehouseId, ct);
    }

    public async Task<Unit> AddUnitAsync(UnitInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.OrgManage);
        Guard.Valid(input);
        if (await repo.UnitCodeExistsAsync(input.Code, ct)) throw DomainException.Conflict("CODE_DUPLICATE");
        if (input.ParentId is { } p && (await scope.AllUnitsAsync(ct)).All(u => u.Id != p)) throw DomainException.NotFound("parent");
        var u = new Unit { Code = input.Code, NameAr = input.NameAr.Trim(), NameEn = input.NameEn?.Trim() ?? "", Echelon = input.Echelon, ParentId = input.ParentId, Dodaac = input.Dodaac };
        await repo.AddAsync(u, ct);
        await uow.SaveChangesAsync(ct);
        return u;
    }

    public async Task<Location> AddLocationAsync(LocationInput input, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.OrgManage);
        Guard.Valid(input);
        await scope.EnsureWarehouseAsync(input.WarehouseId, ct);
        if (await repo.LocationCodeExistsAsync(input.WarehouseId, input.Code, ct)) throw DomainException.Conflict("CODE_DUPLICATE");
        var l = new Location { WarehouseId = input.WarehouseId, Code = input.Code, Type = input.Type, MaxNetExplosiveKg = input.MaxNetExplosiveKg };
        await repo.AddAsync(l, ct);
        await uow.SaveChangesAsync(ct);
        return l;
    }
}

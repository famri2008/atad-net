using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Catalog;

[Authorize(Policy = PermissionPolicyProvider.Prefix + Atad.Domain.Security.Permissions.Catalog)]
public sealed class EditModel(CatalogService catalog) : AtadPage
{
    [BindProperty] public ItemInput Input { get; set; } = new();
    public List<ShelfLifeCode> Codes { get; private set; } = new();

    public async Task OnGetAsync(int? id)
    {
        await LoadAsync();
        if (id is null) return;
        var i = await catalog.GetAsync(id.Value);
        Input = new ItemInput
        {
            Id = i.Id, Fsc = i.Fsc, Niin = i.Niin, NameAr = i.NameAr, NameEn = i.NameEn, UnitOfIssue = i.UnitOfIssue, UnitPrice = i.UnitPrice,
            SupplyClass = i.SupplyClass, Category = i.Category, Dodic = i.Dodic, HazardDivision = i.HazardDivision, CompatibilityGroup = i.CompatibilityGroup,
            UnNumber = i.UnNumber, NetExplosiveKg = i.NetExplosiveKg, Ciic = i.Ciic, Demil = i.Demil, ShelfLifeCode = i.ShelfLifeCode,
            ShelfLifeMonths = i.ShelfLifeMonths, LotControlled = i.LotControlled, SerialControlled = i.SerialControlled,
            CalibrationRequired = i.CalibrationRequired, CalibrationMonths = i.CalibrationMonths, CalibrationStandard = i.CalibrationStandard,
        };
    }

    public Task<IActionResult> OnPostAsync() => Run(async () =>
    {
        var item = await catalog.SaveAsync(Input);
        Flash = L["Saved."] + " " + item.Nsn;
        return RedirectToPage("/Catalog/Index");
    }, LoadAsync);

    private async Task LoadAsync() => Codes = await catalog.ShelfLifeCodesAsync();
}

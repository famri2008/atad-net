using Atad.Business.Services;
using Atad.Domain;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Org;

public sealed class WarehouseModel(OrganizationService org) : AtadPage
{
    [BindProperty] public LocationInput Input { get; set; } = new();
    public Warehouse? Wh { get; private set; }
    public List<Location> Locations { get; private set; } = new();

    public async Task OnGetAsync(int id) { Input.WarehouseId = id; await LoadAsync(); }

    public Task<IActionResult> OnPostAsync() => Run(async () =>
    {
        var l = await org.AddLocationAsync(Input);
        Flash = L["Saved."] + " " + l.Code;
        return RedirectToPage(new { id = Input.WarehouseId });
    }, LoadAsync);

    private async Task LoadAsync()
    {
        Wh = (await org.VisibleWarehousesAsync()).FirstOrDefault(w => w.Id == Input.WarehouseId) ?? throw DomainException.NotFound("warehouse");
        Locations = await org.LocationsAsync(Wh.Id);
    }
}

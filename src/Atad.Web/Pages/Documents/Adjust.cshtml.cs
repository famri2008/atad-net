using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Documents;

[Authorize(Policy = PermissionPolicyProvider.Prefix + Atad.Domain.Security.Permissions.DocCreate)]
public sealed class AdjustModel(DocumentService documents, OrganizationService org, CatalogService catalog) : AtadPage
{
    [BindProperty] public AdjustInput Input { get; set; } = new();
    [BindProperty] public List<ReceiptRow> Rows { get; set; } = new();
    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public List<Item> Items { get; private set; } = new();
    public List<Location> Locations { get; private set; } = new();

    public async Task OnGetAsync(int? wh) { Input.WarehouseId = wh ?? 0; await LoadAsync(); }

    public Task<IActionResult> OnPostAsync()
    {
        ModelState.Remove("Input.Lines");
        return Run(async () =>
        {
            Input.Lines = Rows.Where(r => r.ItemId > 0).Select(r => new AdjustLineInput
            {
                ItemId = r.ItemId, LocationId = r.LocationId, LotNo = r.LotNo?.Trim(), SerialNo = r.SerialNo?.Trim(),
                Condition = r.Condition, Delta = r.Quantity ?? 0, Expiry = r.Expiry,
            }).ToList();
            var d = await documents.CreateAdjustAsync(Input);
            Flash = L["Draft saved."] + " " + d.Number;
            return RedirectToPage("/Documents/Details", new { id = d.Id });
        }, LoadAsync);
    }

    private async Task LoadAsync()
    {
        Warehouses = await org.VisibleWarehousesAsync();
        Items = await catalog.ListActiveAsync();
        if (Input.WarehouseId > 0 && Warehouses.Any(w => w.Id == Input.WarehouseId)) Locations = await org.LocationsAsync(Input.WarehouseId);
        while (Rows.Count < 5) Rows.Add(new ReceiptRow());
    }
}

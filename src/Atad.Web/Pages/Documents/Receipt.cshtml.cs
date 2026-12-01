using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Documents;

/// <summary>UI row (no validation attributes so blank rows can be skipped); mapped to the validated business DTO.</summary>
public sealed class ReceiptRow
{
    public int ItemId { get; set; }
    public int LocationId { get; set; }
    public string? LotNo { get; set; }
    public string? SerialNo { get; set; }
    public string Condition { get; set; } = "A";
    public decimal? Quantity { get; set; }
    public DateOnly? Expiry { get; set; }
    public DateOnly? ManufacturedOn { get; set; }
}

[Authorize(Policy = PermissionPolicyProvider.Prefix + Atad.Domain.Security.Permissions.DocCreate)]
public sealed class ReceiptModel(DocumentService documents, OrganizationService org, CatalogService catalog) : AtadPage
{
    [BindProperty] public ReceiptInput Input { get; set; } = new();
    [BindProperty] public List<ReceiptRow> Rows { get; set; } = new();
    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public List<Item> Items { get; private set; } = new();
    public List<Location> Locations { get; private set; } = new();

    public async Task OnGetAsync(int? wh)
    {
        Input.WarehouseId = wh ?? 0;
        await LoadAsync();
    }

    public Task<IActionResult> OnPostAsync()
    {
        ModelState.Remove("Input.Lines");
        return Run(async () =>
        {
            Input.Lines = Rows.Where(r => r.ItemId > 0).Select(r => new ReceiptLineInput
            {
                ItemId = r.ItemId, LocationId = r.LocationId, LotNo = r.LotNo?.Trim(), SerialNo = r.SerialNo?.Trim(),
                Condition = r.Condition, Quantity = r.Quantity ?? 0, Expiry = r.Expiry, ManufacturedOn = r.ManufacturedOn,
            }).ToList();
            var d = await documents.CreateReceiptAsync(Input);
            Flash = L["Draft saved."] + " " + d.Number;
            return RedirectToPage("/Documents/Details", new { id = d.Id });
        }, LoadAsync);
    }

    private async Task LoadAsync()
    {
        Warehouses = await org.VisibleWarehousesAsync();
        if (Input.WarehouseId == 0 && Warehouses.Count == 1) Input.WarehouseId = Warehouses[0].Id;
        Items = await catalog.ListActiveAsync();
        if (Input.WarehouseId > 0 && Warehouses.Any(w => w.Id == Input.WarehouseId)) Locations = await org.LocationsAsync(Input.WarehouseId);
        while (Rows.Count < 5) Rows.Add(new ReceiptRow());
    }
}

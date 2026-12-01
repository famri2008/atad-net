using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Atad.Web.Pages.Documents;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Requisitions;

[Authorize(Policy = PermissionPolicyProvider.Prefix + Atad.Domain.Security.Permissions.ReqCreate)]
public sealed class CreateModel(RequisitionService requisitions, OrganizationService org, CatalogService catalog) : AtadPage
{
    [BindProperty] public RequisitionInput Input { get; set; } = new();
    [BindProperty] public List<OutboundRow> Rows { get; set; } = new();
    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public IReadOnlyList<Warehouse> AllWarehouses { get; private set; } = [];
    public List<Item> Items { get; private set; } = new();

    public Task OnGetAsync() => LoadAsync();

    public Task<IActionResult> OnPostAsync()
    {
        ModelState.Remove("Input.Lines");
        return Run(async () =>
        {
            Input.Lines = Rows.Where(r => r.ItemId > 0).Select(r => new RequisitionLineInput { ItemId = r.ItemId, Quantity = r.Quantity ?? 0 }).ToList();
            var r = await requisitions.CreateAsync(Input);
            Flash = L["Saved."] + " " + r.Number;
            return RedirectToPage("/Requisitions/Details", new { id = r.Id });
        }, LoadAsync);
    }

    private async Task LoadAsync()
    {
        Warehouses = await org.VisibleWarehousesAsync();
        AllWarehouses = await org.AllWarehousesAsync();
        Items = await catalog.ListActiveAsync();
        while (Rows.Count < 5) Rows.Add(new OutboundRow());
    }
}

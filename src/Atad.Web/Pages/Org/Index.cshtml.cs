using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Org;

public sealed class IndexModel(OrganizationService org) : AtadPage
{
    [BindProperty] public UnitInput Input { get; set; } = new();
    public IReadOnlyList<Unit> Units { get; private set; } = [];
    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public List<(Unit Unit, int Depth)> Tree { get; } = new();

    public Task OnGetAsync() => LoadAsync();

    public Task<IActionResult> OnPostAsync() => Run(async () =>
    {
        var u = await org.AddUnitAsync(Input);
        Flash = L["Saved."] + " " + u.Code;
        return RedirectToPage();
    }, LoadAsync);

    private async Task LoadAsync()
    {
        Units = await org.VisibleUnitsAsync();
        Warehouses = await org.VisibleWarehousesAsync();
        var ids = Units.Select(u => u.Id).ToHashSet();
        void Walk(Unit u, int d)
        {
            Tree.Add((u, d));
            foreach (var c in Units.Where(x => x.ParentId == u.Id).OrderBy(x => x.Code)) Walk(c, d + 1);
        }
        foreach (var root in Units.Where(u => u.ParentId is null || !ids.Contains(u.ParentId.Value)).OrderBy(u => u.Code)) Walk(root, 0);
    }
}

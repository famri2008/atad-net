using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.ShelfLife;

public sealed class IndexModel(ShelfLifeService shelfLife, OrganizationService org) : AtadPage
{
    [BindProperty(SupportsGet = true, Name = "wh")] public int? Wh { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    [BindProperty(SupportsGet = true, Name = "band")] public StatusBand? Band { get; set; }
    [BindProperty(SupportsGet = true, Name = "days")] public int? Days { get; set; }
    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public List<ShelfLifeRow> Rows { get; private set; } = new();
    public BandSummary? Summary { get; private set; }

    public Task OnGetAsync() => LoadAsync();

    public Task<IActionResult> OnPostOpenedAsync(int balanceId) => Run(async () =>
    {
        await shelfLife.MarkOpenedAsync(balanceId);
        Flash = L["Marked as opened."];
        return RedirectToPage(new { wh = Wh, q = Q, band = Band, days = Days });
    }, LoadAsync);

    private async Task LoadAsync()
    {
        Warehouses = await org.VisibleWarehousesAsync();
        (Rows, Summary) = await shelfLife.SearchAsync(Wh, Q, Band, Days);
    }
}

using Atad.Business.Services;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Stock;

public sealed class IndexModel(DocumentService documents, OrganizationService org) : AtadPage
{
    [FromQuery(Name = "wh")] public int? Wh { get; set; }
    [FromQuery(Name = "q")] public string? Q { get; set; }
    [FromQuery(Name = "p")] public int P { get; set; } = 1;
    public IReadOnlyList<Warehouse> Warehouses { get; private set; } = [];
    public PagedResult<StockBalance>? Result { get; private set; }

    public async Task OnGetAsync()
    {
        Warehouses = await org.VisibleWarehousesAsync();
        Result = await documents.StockAsync(Wh, Q, new PageRequest(P, 100));
    }
}

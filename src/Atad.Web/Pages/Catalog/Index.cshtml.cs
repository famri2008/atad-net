using Atad.Business.Services;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Catalog;

public sealed class IndexModel(CatalogService catalog) : AtadPage
{
    [FromQuery(Name = "q")] public string? Q { get; set; }
    [FromQuery(Name = "cat")] public string? Cat { get; set; }
    [FromQuery(Name = "p")] public int P { get; set; } = 1;
    public PagedResult<Item>? Result { get; private set; }

    public async Task OnGetAsync()
        => Result = await catalog.SearchAsync(new ItemQuery(Q, string.IsNullOrEmpty(Cat) ? null : Cat, null, new PageRequest(P, 50)), HttpContext.RequestAborted);
}

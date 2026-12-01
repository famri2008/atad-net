using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.ShelfLife;

public sealed class ExtensionsModel(ShelfLifeService shelfLife) : AtadPage
{
    [FromQuery(Name = "status")] public ApprovalStatus? Status { get; set; }
    public List<LotExtension> Rows { get; private set; } = new();
    public async Task OnGetAsync() => Rows = await shelfLife.ExtensionsAsync(Status);
}

using System.ComponentModel.DataAnnotations;
using Atad.Business.Services;
using Atad.Domain;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.ShelfLife;

[Authorize(Policy = PermissionPolicyProvider.Prefix + Atad.Domain.Security.Permissions.AssetManage)]
public sealed class RequestModel(ShelfLifeService shelfLife) : AtadPage
{
    [BindProperty(SupportsGet = true)] public int BalanceId { get; set; }
    [BindProperty, Required] public DateOnly? NewExpiry { get; set; }
    [BindProperty, Required, StringLength(500, MinimumLength = 5, ErrorMessage = "REASON_REQUIRED")] public string Reason { get; set; } = "";
    public ShelfLifeRow? Row { get; private set; }

    public Task OnGetAsync() => LoadAsync();

    public Task<IActionResult> OnPostAsync() => Run(async () =>
    {
        var e = await shelfLife.RequestExtensionAsync(BalanceId, NewExpiry!.Value, Reason);
        Flash = L["Extension request submitted."];
        return RedirectToPage("/ShelfLife/Extension", new { id = e.Id });
    }, LoadAsync);

    private async Task LoadAsync()
    {
        var (rows, _) = await shelfLife.SearchAsync(null, null, null, null);
        Row = rows.FirstOrDefault(r => r.Balance.Id == BalanceId) ?? throw DomainException.NotFound("stock line");
    }
}

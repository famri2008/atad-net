using Atad.Business.Services;
using Atad.DataAccess.Identity;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Admin;

public sealed class UserModel(UserService users, OrganizationService org) : AtadPage
{
    [BindProperty] public UserInput Input { get; set; } = new();
    public AtadUser? Account { get; private set; }
    public IReadOnlyList<Unit> Units { get; private set; } = [];
    public List<UnitGrant> Grants { get; private set; } = new();
    public string? TempPassword { get; private set; }

    public async Task OnGetAsync(int id)
    {
        await LoadAsync(id);
        Input = new UserInput { UserName = Account!.UserName!, Rank = Account.Rank, Position = Account.Position, Role = Account.RoleCode, HomeUnitId = Account.HomeUnitId };
    }

    public Task<IActionResult> OnPostSaveAsync(int id) => Run(async () =>
    {
        await users.UpdateAsync(id, Input);
        Flash = L["Saved."];
        return RedirectToPage(new { id });
    }, () => LoadAsync(id));

    public Task<IActionResult> OnPostResetAsync(int id)
    {
        ModelState.Clear();
        return Run(async () =>
        {
            TempPassword = await users.ResetPasswordAsync(id);
            await LoadAsync(id);
            Input = new UserInput { UserName = Account!.UserName!, Rank = Account.Rank, Position = Account.Position, Role = Account.RoleCode, HomeUnitId = Account.HomeUnitId };
            return Page();
        }, () => LoadAsync(id));
    }

    public Task<IActionResult> OnPostActiveAsync(int id, bool active)
    {
        ModelState.Clear();
        return Run(async () =>
        {
            await users.SetActiveAsync(id, active);
            Flash = L["Saved."];
            return RedirectToPage(new { id });
        }, () => LoadAsync(id));
    }

    public Task<IActionResult> OnPostGrantsAsync(int id, int[] granted, int[] children)
    {
        ModelState.Clear();
        return Run(async () =>
        {
            await users.SetGrantsAsync(id, granted.Distinct().Select(g => (g, children.Contains(g))));
            Flash = L["Saved."];
            return RedirectToPage(new { id });
        }, () => LoadAsync(id));
    }

    private async Task LoadAsync(int id)
    {
        Account = await users.GetAsync(id);
        Units = await org.AllUnitsAsync();
        Grants = await users.GrantsAsync(id);
    }
}

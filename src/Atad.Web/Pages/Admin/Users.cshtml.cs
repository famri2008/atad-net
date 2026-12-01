using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Admin;

public sealed class UsersModel(UserService users, OrganizationService org) : AtadPage
{
    [BindProperty] public UserInput Input { get; set; } = new();
    public List<UserRow> Rows { get; private set; } = new();
    public IReadOnlyList<Unit> Units { get; private set; } = [];
    public string? TempPassword { get; private set; }
    public string? CreatedUser { get; private set; }

    public Task OnGetAsync() => LoadAsync();

    public Task<IActionResult> OnPostAsync() => Run(async () =>
    {
        Input.UserName = Input.UserName.Trim().ToLowerInvariant();
        var (u, pwd) = await users.CreateAsync(Input);
        // Rendered directly (not via redirect/TempData) so the one-time password never travels in a cookie.
        TempPassword = pwd;
        CreatedUser = u.UserName;
        Input = new UserInput();
        ModelState.Clear();
        await LoadAsync();
        return Page();
    }, LoadAsync);

    private async Task LoadAsync()
    {
        Rows = users.List();
        Units = await org.AllUnitsAsync();
    }
}

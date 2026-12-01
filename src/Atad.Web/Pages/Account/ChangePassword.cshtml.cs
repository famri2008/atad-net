using System.ComponentModel.DataAnnotations;
using Atad.Business.Services;
using Atad.DataAccess.Identity;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Account;

public sealed class ChangePasswordModel(UserService usersSvc, UserManager<AtadUser> users, SignInManager<AtadUser> signIn) : AtadPage
{
    [BindProperty, Required, DataType(DataType.Password), StringLength(128)] public string Current { get; set; } = "";
    [BindProperty, Required, DataType(DataType.Password), StringLength(128, MinimumLength = 12, ErrorMessage = "PasswordTooShort")] public string NewPassword { get; set; } = "";
    [BindProperty, Required, DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "PASSWORD_MISMATCH")] public string Confirm { get; set; } = "";

    public void OnGet() { }

    public Task<IActionResult> OnPostAsync() => Run(async () =>
    {
        await usersSvc.ChangeOwnPasswordAsync(Current, NewPassword);
        var u = await users.GetUserAsync(User);
        if (u is not null) await signIn.RefreshSignInAsync(u);   // re-issue cookie without the must-change claim
        Flash = L["Password changed."];
        return RedirectToPage("/Index");
    });
}

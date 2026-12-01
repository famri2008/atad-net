using Atad.Business.Services;
using Atad.DataAccess.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Atad.Web.Pages.Account;

public sealed class LogoutModel(SignInManager<AtadUser> signIn, AuditService audit) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Index");

    public async Task<IActionResult> OnPostAsync()
    {
        await audit.LogAsync("AUTH.LOGOUT", "User", User.Identity?.Name);
        await signIn.SignOutAsync();
        return RedirectToPage("/Account/Login");
    }
}

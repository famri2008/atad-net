using System.ComponentModel.DataAnnotations;
using Atad.Business.Services;
using Atad.DataAccess.Identity;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Atad.Web.Pages.Account;

[EnableRateLimiting("login")]
public sealed class LoginModel(SignInManager<AtadUser> signIn, UserManager<AtadUser> users, AuditService audit, ILogger<LoginModel> log) : AtadPage
{
    [BindProperty, Required, StringLength(40)] public string UserName { get; set; } = "";
    [BindProperty, Required, StringLength(128), DataType(DataType.Password)] public string Password { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var name = UserName.Trim().ToLowerInvariant();
        var user = await users.FindByNameAsync(name);
        // Same generic message for unknown user, wrong password, disabled or locked account (no user enumeration).
        if (user is null || !user.Active)
        {
            await audit.LogAsync("AUTH.LOGIN_FAILED", "User", name, user is null ? "unknown" : "disabled", userName: "anonymous");
            log.LogWarning("Failed sign-in for {User}", name);
            ModelState.AddModelError("", Err("LOGIN_FAILED"));
            return Page();
        }
        var res = await signIn.PasswordSignInAsync(user, Password, isPersistent: false, lockoutOnFailure: true);
        if (res.Succeeded)
        {
            user.LastLoginAt = DateTime.UtcNow;
            await users.UpdateAsync(user);
            await audit.LogAsync("AUTH.LOGIN", "User", name, userName: name);
            return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/");
        }
        await audit.LogAsync(res.IsLockedOut ? "AUTH.LOCKED_OUT" : "AUTH.LOGIN_FAILED", "User", name, userName: "anonymous");
        log.LogWarning("Failed sign-in for {User} (locked: {Locked})", name, res.IsLockedOut);
        ModelState.AddModelError("", Err(res.IsLockedOut ? "LOCKED_OUT" : "LOGIN_FAILED"));
        return Page();
    }
}

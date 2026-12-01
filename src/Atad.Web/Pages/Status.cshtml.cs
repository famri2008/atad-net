using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages;

[IgnoreAntiforgeryToken]
public sealed class StatusModel : AtadPage
{
    public int Code { get; private set; }
    public string Message { get; private set; } = "";

    public void OnGet(int code) => Fill(code);
    public void OnPost(int code) => Fill(code);

    private void Fill(int code)
    {
        Code = code is >= 400 and < 600 ? code : 500;
        var specific = HttpContext.Items["atad.error"] as string;
        Message = specific is not null ? Err(specific) : Code switch
        {
            400 => L["The request could not be processed."],
            403 => L["You do not have permission to perform this action."],
            404 => L["The requested page or record was not found."],
            409 => L["The record was changed by another user. Reload and try again."],
            429 => L["Too many attempts. Please wait a minute and try again."],
            _ => L["An unexpected error occurred. The details were recorded in the server log."],
        };
    }
}

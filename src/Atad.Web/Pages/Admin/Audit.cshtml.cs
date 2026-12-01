using Atad.Business.Services;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Admin;

public sealed class AuditModel(AuditService audit) : AtadPage
{
    [FromQuery(Name = "user")] public string? UserFilter { get; set; }
    [FromQuery(Name = "action")] public string? ActionFilter { get; set; }
    [FromQuery(Name = "p")] public int P { get; set; } = 1;
    public PagedResult<AuditEntry>? Result { get; private set; }
    public async Task OnGetAsync() => Result = await audit.SearchAsync(new AuditQuery(UserFilter, ActionFilter, new PageRequest(P, 100)));
}

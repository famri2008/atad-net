using Atad.Business.Services;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Requisitions;

public sealed class IndexModel(RequisitionService requisitions) : AtadPage
{
    [FromQuery(Name = "status")] public RequisitionStatus? Status { get; set; }
    [FromQuery(Name = "p")] public int P { get; set; } = 1;
    public PagedResult<Requisition>? Result { get; private set; }
    public async Task OnGetAsync() => Result = await requisitions.ListAsync(Status, new PageRequest(P, 50));
}

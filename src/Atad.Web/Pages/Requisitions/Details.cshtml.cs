using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Requisitions;

public sealed class DetailsModel(RequisitionService requisitions) : AtadPage
{
    public Requisition? Req { get; private set; }

    public async Task OnGetAsync(int id) => Req = await requisitions.GetAsync(id);

    public Task<IActionResult> OnPostSubmitAsync(int id) => Do(id, () => requisitions.SubmitAsync(id), "Submitted.");
    public Task<IActionResult> OnPostDecideAsync(int id, bool approve, string? note) => Do(id, () => requisitions.DecideAsync(id, approve, note), approve ? "Approved." : "Rejected.");
    public Task<IActionResult> OnPostFulfilAsync(int id) => Do(id, () => requisitions.FulfilAsync(id), "Transfer issued and in transit.");
    public Task<IActionResult> OnPostCancelAsync(int id) => Do(id, () => requisitions.CancelAsync(id), "Cancelled.");

    private Task<IActionResult> Do(int id, Func<Task> action, string message) => Run(async () =>
    {
        await action();
        Flash = L[message];
        return RedirectToPage(new { id });
    }, async () => Req = await requisitions.GetAsync(id));
}

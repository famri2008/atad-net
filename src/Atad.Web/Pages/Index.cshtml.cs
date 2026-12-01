using Atad.Business;
using Atad.Web.Infrastructure;

namespace Atad.Web.Pages;

public sealed class IndexModel(DashboardService dashboard) : AtadPage
{
    public DashboardView? View { get; private set; }
    public async Task OnGetAsync() => View = await dashboard.GetAsync(HttpContext.RequestAborted);
}

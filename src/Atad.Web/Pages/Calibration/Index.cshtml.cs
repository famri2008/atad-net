using Atad.Business.Services;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Calibration;

public sealed class IndexModel(CalibrationService calibration) : AtadPage
{
    [FromQuery(Name = "q")] public string? Q { get; set; }
    [FromQuery(Name = "band")] public StatusBand? Band { get; set; }
    public List<CalibrationRow> Rows { get; private set; } = new();
    public BandSummary? Summary { get; private set; }
    public async Task OnGetAsync() => (Rows, Summary) = await calibration.SearchAsync(Q, Band);
}

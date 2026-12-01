using Atad.Business.Services;
using Atad.Domain;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Calibration;

public sealed class AssetModel(CalibrationService calibration, AttachmentService attachments) : AtadPage
{
    public Asset? Asset { get; private set; }
    public CalibrationRow? Row { get; private set; }
    public List<CalibrationRecord> Records { get; private set; } = new();
    public List<CalibrationExtension> Extensions { get; private set; } = new();
    public Dictionary<int, List<Attachment>> RecordFiles { get; } = new();
    public Dictionary<int, List<Attachment>> ExtensionFiles { get; } = new();

    public Task OnGetAsync(int id) => LoadAsync(id);

    public Task<IActionResult> OnPostRecordAsync(int id, DateOnly? calibratedOn, CalibrationResult result, string? certificateNo, string? lab, IFormFile? file)
        => Do(id, () => calibration.RecordAsync(id, calibratedOn ?? throw new DomainException("DATE_REQUIRED"), result, certificateNo, lab, file.ToUpload()), "Calibration recorded.");

    public Task<IActionResult> OnPostExtendAsync(int id, int days, string? reason)
        => Do(id, () => calibration.RequestExtensionAsync(id, days, reason ?? ""), "Extension request submitted.");

    public Task<IActionResult> OnPostExtCertAsync(int id, int extensionId, IFormFile? file)
        => Do(id, () => calibration.UploadExtensionCertificateAsync(extensionId, file.ToUpload() ?? throw new DomainException("FILE_REQUIRED")), "Certificate attached.");

    public Task<IActionResult> OnPostDecideAsync(int id, int extensionId, bool approve, string? note)
        => Do(id, () => calibration.DecideExtensionAsync(extensionId, approve, note ?? ""), approve ? "Approved." : "Rejected.");

    private Task<IActionResult> Do(int id, Func<Task> action, string message) => Run(async () =>
    {
        await action();
        Flash = L[message];
        return RedirectToPage(new { id });
    }, () => LoadAsync(id));

    private async Task LoadAsync(int id)
    {
        (Asset, Row, Records, Extensions) = await calibration.DetailsAsync(id);
        foreach (var r in Records) RecordFiles[r.Id] = await attachments.ListAsync(AttachmentOwner.CalibrationRecord, r.Id);
        foreach (var e in Extensions) ExtensionFiles[e.Id] = await attachments.ListAsync(AttachmentOwner.CalibrationExtension, e.Id);
    }
}

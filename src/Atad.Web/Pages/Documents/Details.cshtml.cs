using Atad.Business.Services;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Documents;

public sealed class DetailsModel(DocumentService documents, OrganizationService org, ScopeService scope) : AtadPage
{
    public Document? Doc { get; private set; }
    public List<ReceiptCertificate> Certificates { get; private set; } = new();
    public List<Location> DestinationLocations { get; private set; } = new();

    public Task OnGetAsync(int id) => LoadAsync(id);

    public Task<IActionResult> OnPostPostAsync(int id) => Run(async () =>
    {
        var d = await documents.PostAsync(id);
        Flash = L["Document posted."] + " " + d.Number;
        return RedirectToPage(new { id });
    }, () => LoadAsync(id));

    public Task<IActionResult> OnPostReceiveAsync(int id, int locationId) => Run(async () =>
    {
        await documents.ReceiveTransferAsync(id, locationId);
        Flash = L["Transfer received."];
        return RedirectToPage(new { id });
    }, () => LoadAsync(id));

    public Task<IActionResult> OnPostCertAsync(int id, int lineId, string certNo, IFormFile? file) => Run(async () =>
    {
        var upload = file.ToUpload() ?? throw new Atad.Domain.DomainException("FILE_REQUIRED");
        await documents.AddCertificateAsync(id, lineId, certNo ?? "", null, upload);
        Flash = L["Certificate attached."];
        return RedirectToPage(new { id });
    }, () => LoadAsync(id));

    private async Task LoadAsync(int id)
    {
        Doc = await documents.GetAsync(id);
        Certificates = await documents.CertificatesAsync(id);
        if (Doc.Type == DocumentType.Transfer && Doc.ToWarehouseId is { } to && (await scope.WarehouseIdsAsync()).Contains(to))
            DestinationLocations = await org.LocationsAsync(to);
    }
}

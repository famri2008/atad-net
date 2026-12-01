using Atad.Business.Services;
using Atad.Domain;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.ShelfLife;

public sealed class ExtensionModel(ShelfLifeService shelfLife, AttachmentService attachments) : AtadPage
{
    public LotExtension? Ext { get; private set; }
    public List<Attachment> Files { get; private set; } = new();

    public Task OnGetAsync(int id) => LoadAsync(id);

    public Task<IActionResult> OnPostInspectAsync(int id, bool pass, string? note)
        => Do(id, () => shelfLife.InspectAsync(id, pass, note ?? ""), "Inspection recorded.");

    public Task<IActionResult> OnPostDecideAsync(int id, bool approve, string? note)
        => Do(id, () => shelfLife.DecideAsync(id, approve, note ?? ""), approve ? "Approved." : "Rejected.");

    public Task<IActionResult> OnPostCertAsync(int id, IFormFile? file)
        => Do(id, () => shelfLife.UploadCertificateAsync(id, file.ToUpload() ?? throw new DomainException("FILE_REQUIRED")), "Certificate attached.");

    private Task<IActionResult> Do(int id, Func<Task> action, string message) => Run(async () =>
    {
        await action();
        Flash = L[message];
        return RedirectToPage(new { id });
    }, () => LoadAsync(id));

    private async Task LoadAsync(int id)
    {
        Ext = await shelfLife.GetExtensionAsync(id);
        Files = await attachments.ListAsync(AttachmentOwner.LotExtension, id);
    }
}

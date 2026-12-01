using Atad.Business.Services;
using Atad.Domain;
using Atad.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace Atad.Web.Pages.Admin;

[RequestSizeLimit(1L * 1024 * 1024 * 1024)]
[RequestFormLimits(MultipartBodyLengthLimit = 1L * 1024 * 1024 * 1024)]
public sealed class BackupModel(BackupService backups, AuditService audit) : AtadPage
{
    public List<BackupInfo> Backups { get; private set; } = new();

    public void OnGet() => Backups = backups.List();

    public async Task<IActionResult> OnGetDownloadAsync(string? name)
    {
        var path = backups.PathOf(name);      // validated name, path-traversal safe
        await audit.LogAsync("BACKUP.DOWNLOAD", "Backup", Path.GetFileName(path), null, ct: HttpContext.RequestAborted);
        return PhysicalFile(path, "application/zip", Path.GetFileName(path));
    }

    public Task<IActionResult> OnPostCreateAsync() => Run(async () =>
    {
        var b = await backups.CreateAsync(ct: HttpContext.RequestAborted);
        Flash = L["Backup created."] + " " + b.Name;
        return RedirectToPage();
    }, Reload);

    public Task<IActionResult> OnPostRestoreStoredAsync(string name) => Run(async () =>
    {
        await using (var fs = System.IO.File.OpenRead(backups.PathOf(name)))
            await backups.RestoreAsync(fs, name);
        return RedirectToPage("/Account/Login");
    }, Reload);

    public Task<IActionResult> OnPostUploadAsync(IFormFile? file) => Run(async () =>
    {
        if (file is null || file.Length == 0) throw new DomainException("FILE_REQUIRED");
        if (!file.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) throw new DomainException("BACKUP_INVALID");
        await using (var s = file.OpenReadStream())
            await backups.RestoreAsync(s, Path.GetFileName(file.FileName));
        return RedirectToPage("/Account/Login");
    }, Reload);

    private Task Reload() { Backups = backups.List(); return Task.CompletedTask; }
}

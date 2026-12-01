using System.Security.Cryptography;
using Atad.Business.Common;
using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Atad.Domain.Enums;
using Atad.Domain.Security;
using Microsoft.Extensions.Options;

namespace Atad.Business.Services;

/// <summary>
/// Secure upload handling: extension allow-list, size cap, magic-byte (content) verification,
/// sanitized display name, random server-side stored name, SHA-256 fingerprint, owner scope checks.
/// </summary>
public sealed class AttachmentService(
    IAttachmentRepository repo, IAttachmentStore store, IUnitOfWork uow, ICurrentUser user, IClock clock,
    IOptions<AtadOptions> options, AuditService audit,
    IDocumentRepository docs, IAssetRepository assets, ILotExtensionRepository lotExt, ScopeService scope)
{
    private static readonly Dictionary<string, (string Mime, byte[][] Magic)> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = ("application/pdf", new[] { "%PDF-"u8.ToArray() }),
        [".png"] = ("image/png", new[] { new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A } }),
        [".jpg"] = ("image/jpeg", new[] { new byte[] { 0xFF, 0xD8, 0xFF } }),
        [".jpeg"] = ("image/jpeg", new[] { new byte[] { 0xFF, 0xD8, 0xFF } }),
    };

    public static string AllowedExtensions => string.Join(",", Allowed.Keys);

    public static string SanitizeName(string name)
    {
        var n = Path.GetFileName(name.Replace('\\', '/'));
        var invalid = Path.GetInvalidFileNameChars();
        n = new string(n.Where(c => !char.IsControl(c) && !invalid.Contains(c) && c is not ('<' or '>' or '"' or '\'' or '`')).ToArray()).Trim(' ', '.');
        return string.IsNullOrEmpty(n) ? "file" : n.Length > 120 ? n[^120..] : n;
    }

    /// <summary>Validates and stores an upload. Caller must already have verified permission on the owner.</summary>
    internal async Task<Attachment> SaveAsync(AttachmentOwner owner, int ownerId, AttachmentKind kind, FileUpload file, CancellationToken ct)
    {
        if (file.Length <= 0) throw new DomainException("FILE_EMPTY");
        if (file.Length > options.Value.MaxUploadBytes) throw new DomainException("FILE_TOO_LARGE");
        var display = SanitizeName(file.FileName);
        var ext = Path.GetExtension(display).ToLowerInvariant();
        if (!Allowed.TryGetValue(ext, out var rule)) throw new DomainException("FILE_TYPE_NOT_ALLOWED");

        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        if (buffer.Length > options.Value.MaxUploadBytes) throw new DomainException("FILE_TOO_LARGE");
        var bytes = buffer.ToArray();
        if (!rule.Magic.Any(m => bytes.Length >= m.Length && bytes.AsSpan(0, m.Length).SequenceEqual(m)))
            throw new DomainException("FILE_CONTENT_MISMATCH");   // extension does not match actual content

        var stored = Guid.NewGuid().ToString("N") + ext;
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        buffer.Position = 0;
        await store.SaveAsync(stored, buffer, ct);

        var a = new Attachment
        {
            OwnerType = owner, OwnerId = ownerId, Kind = kind, OriginalName = display, StoredName = stored,
            ContentType = rule.Mime, Size = buffer.Length, Sha256 = sha, UploadedBy = user.UserName, UploadedAt = clock.UtcNow,
        };
        try
        {
            await repo.AddAsync(a, ct);
            await uow.SaveChangesAsync(ct);
        }
        catch
        {
            store.Delete(stored);
            throw;
        }
        return a;
    }

    public Task<List<Attachment>> ListAsync(AttachmentOwner owner, int ownerId, CancellationToken ct = default) => repo.ListAsync(owner, ownerId, ct);

    /// <summary>Opens an attachment for download after re-checking that its owner is inside the caller's scope.</summary>
    public async Task<(Attachment Meta, Stream Content)> OpenAsync(int id, CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var a = await repo.GetAsync(id, ct) ?? throw DomainException.NotFound("attachment");
        var wh = a.OwnerType switch
        {
            AttachmentOwner.Document => (await docs.GetAsync(a.OwnerId, ct))?.WarehouseId,
            AttachmentOwner.LotExtension => (await lotExt.GetAsync(a.OwnerId, ct))?.WarehouseId,
            AttachmentOwner.CalibrationExtension => (await assets.ExtensionAsync(a.OwnerId, ct))?.Asset?.WarehouseId,
            AttachmentOwner.CalibrationRecord => await CalWarehouse(a.OwnerId, ct),
            _ => null,
        } ?? throw DomainException.NotFound("attachment");
        var doc = a.OwnerType == AttachmentOwner.Document ? await docs.GetAsync(a.OwnerId, ct) : null;
        var inScope = (await scope.WarehouseIdsAsync(ct)).Contains(wh) || (doc?.ToWarehouseId is { } tw && (await scope.WarehouseIdsAsync(ct)).Contains(tw));
        if (!inScope) throw DomainException.Forbidden("OUT_OF_SCOPE");
        var stream = store.OpenRead(a.StoredName) ?? throw DomainException.NotFound("attachment");
        await audit.LogAsync("FILE.DOWNLOAD", "Attachment", a.Id.ToString(), null, ct: ct);
        return (a, stream);
    }

    private async Task<int?> CalWarehouse(int recordId, CancellationToken ct)
        => (await assets.RecordAsync(recordId, ct))?.Asset?.WarehouseId;
}

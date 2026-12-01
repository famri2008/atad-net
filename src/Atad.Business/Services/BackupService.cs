using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Atad.Business.Common;
using Atad.DataAccess;
using Atad.Domain;
using Atad.Domain.Abstractions;
using Atad.Domain.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atad.Business.Services;

public sealed record BackupInfo(string Name, long Size, DateTime CreatedUtc);

/// <summary>
/// Backup/restore replacing BACKUP-DATA.bat / RESTORE-DATA.bat. A backup is a zip with a consistent online
/// snapshot of the SQLite database, the attachments and a manifest with SHA-256 hashes. Restore validates
/// every entry (allow-list, no traversal, size caps), verifies hashes and PRAGMA integrity_check, takes a
/// safety backup first, then swaps data in.
/// </summary>
public sealed partial class BackupService(
    IDatabaseMaintenance db, StorageOptions storage, IAttachmentStore attachments, ICurrentUser user,
    AuditService audit, IOptions<AtadOptions> options, ILogger<BackupService> log)
{
    private const long MaxEntryBytes = 2L * 1024 * 1024 * 1024;     // 2 GB per entry (zip-bomb guard)
    private const long MaxTotalBytes = 8L * 1024 * 1024 * 1024;
    private const int MaxEntries = 100_000;
    private static readonly SemaphoreSlim Lock = new(1, 1);

    [GeneratedRegex(@"^atad-\d{8}-\d{6}(-[a-z]+)?\.zip$")] private static partial Regex BackupName();
    [GeneratedRegex(@"^attachments/[A-Za-z0-9-]{1,70}\.[a-z]{2,5}$")] private static partial Regex AttachmentEntry();

    public string BackupDirectory => Path.Combine(storage.DataDirectory, "backups");

    /// <summary>System-initiated operations (CLI) skip the interactive permission check.</summary>
    public bool SystemContext { get; set; }

    private void Authorize()
    {
        if (!SystemContext) Guard.Require(user, Permissions.BackupManage);
        if (!db.SupportsFileBackup) throw new DomainException("BACKUP_PROVIDER_UNSUPPORTED");
    }

    public List<BackupInfo> List()
    {
        Authorize();
        Directory.CreateDirectory(BackupDirectory);
        return new DirectoryInfo(BackupDirectory).GetFiles("atad-*.zip").Where(f => BackupName().IsMatch(f.Name))
            .OrderByDescending(f => f.Name).Select(f => new BackupInfo(f.Name, f.Length, f.CreationTimeUtc)).ToList();
    }

    /// <summary>Returns a validated absolute path for a backup file name (path-traversal safe).</summary>
    public string PathOf(string? name)
    {
        Authorize();
        if (string.IsNullOrEmpty(name) || !BackupName().IsMatch(name)) throw new DomainException("BACKUP_NAME_INVALID");
        var full = Path.GetFullPath(Path.Combine(BackupDirectory, name));
        if (!full.StartsWith(Path.GetFullPath(BackupDirectory) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(full))
            throw DomainException.NotFound("backup");
        return full;
    }

    public async Task<BackupInfo> CreateAsync(string? suffix = null, string? outputDirectory = null, CancellationToken ct = default)
    {
        Authorize();
        await Lock.WaitAsync(ct);
        try { return await CreateCoreAsync(suffix, outputDirectory, ct); }
        finally { Lock.Release(); }
    }

    private async Task<BackupInfo> CreateCoreAsync(string? suffix, string? outputDirectory, CancellationToken ct)
    {
        var dir = outputDirectory is null ? BackupDirectory : Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(dir);
        var name = $"atad-{DateTime.UtcNow:yyyyMMdd-HHmmss}{(suffix is null ? "" : "-" + suffix)}.zip";
        var target = Path.Combine(dir, name);
        var tmp = Path.Combine(storage.DataDirectory, "tmp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var dbFile = Path.Combine(tmp, "atad.db");
            await db.BackupToFileAsync(dbFile, ct);
            var hashes = new Dictionary<string, string> { ["atad.db"] = await HashAsync(dbFile, ct) };
            await using (var fs = new FileStream(target + ".part", FileMode.CreateNew))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(dbFile, "atad.db", CompressionLevel.Optimal);
                foreach (var f in Directory.EnumerateFiles(attachments.Root))
                {
                    var entry = "attachments/" + Path.GetFileName(f);
                    if (!AttachmentEntry().IsMatch(entry)) continue;
                    zip.CreateEntryFromFile(f, entry, CompressionLevel.Optimal);
                    hashes[entry] = await HashAsync(f, ct);
                }
                var manifest = zip.CreateEntry("manifest.json");
                await using var ms = manifest.Open();
                await JsonSerializer.SerializeAsync(ms, new Manifest(1, DateTime.UtcNow, hashes), cancellationToken: ct);
            }
            File.Move(target + ".part", target);
            if (outputDirectory is null) Prune();
            await SafeAudit("BACKUP.CREATE", name, ct);
            log.LogInformation("Backup created {Name}", name);
            return new BackupInfo(name, new FileInfo(target).Length, DateTime.UtcNow);
        }
        finally
        {
            TryDelete(tmp);
            if (File.Exists(target + ".part")) File.Delete(target + ".part");
        }
    }

    /// <summary>Restores from an uploaded or stored zip. The current state is backed up first ("pre-restore").</summary>
    public async Task RestoreAsync(Stream zipStream, string sourceLabel, CancellationToken ct = default)
    {
        Authorize();
        await Lock.WaitAsync(ct);
        var work = Path.Combine(storage.DataDirectory, "tmp", Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(work, "attachments"));
            Manifest? manifest = null;
            long total = 0;
            using (var zip = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true))
            {
                if (zip.Entries.Count > MaxEntries) throw new DomainException("BACKUP_INVALID");
                foreach (var e in zip.Entries)
                {
                    var name = e.FullName.Replace('\\', '/');
                    var allowed = name is "atad.db" or "manifest.json" || AttachmentEntry().IsMatch(name);
                    if (!allowed || name.Contains("..") || Path.IsPathRooted(name)) throw new DomainException("BACKUP_ENTRY_REJECTED");
                    if (e.Length > MaxEntryBytes || (total += e.Length) > MaxTotalBytes) throw new DomainException("BACKUP_TOO_LARGE");
                    var dest = Path.GetFullPath(Path.Combine(work, name));
                    if (!dest.StartsWith(work + Path.DirectorySeparatorChar, StringComparison.Ordinal)) throw new DomainException("BACKUP_ENTRY_REJECTED");
                    if (name == "manifest.json")
                    {
                        await using var ms = e.Open();
                        manifest = await JsonSerializer.DeserializeAsync<Manifest>(ms, cancellationToken: ct);   // typed, non-polymorphic
                        continue;
                    }
                    await using var src = e.Open();
                    await using var dst = new FileStream(dest, FileMode.CreateNew);
                    await CopyLimitedAsync(src, dst, MaxEntryBytes, ct);
                }
            }
            var dbFile = Path.Combine(work, "atad.db");
            if (manifest is null || !File.Exists(dbFile)) throw new DomainException("BACKUP_INVALID");
            foreach (var (entry, hash) in manifest.Sha256)
            {
                var f = Path.GetFullPath(Path.Combine(work, entry));
                if (!f.StartsWith(work + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(f) || await HashAsync(f, ct) != hash)
                    throw new DomainException("BACKUP_HASH_MISMATCH");
            }
            var check = await db.IntegrityCheckAsync(dbFile, ct);
            if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase)) throw new DomainException("BACKUP_INTEGRITY_FAILED");

            await CreateCoreAsync("prerestore", null, ct);     // safety net
            await db.RestoreFromFileAsync(dbFile, ct);
            foreach (var f in Directory.EnumerateFiles(attachments.Root)) File.Delete(f);
            foreach (var f in Directory.EnumerateFiles(Path.Combine(work, "attachments")))
                File.Copy(f, Path.Combine(attachments.Root, Path.GetFileName(f)));
            await SafeAudit("BACKUP.RESTORE", sourceLabel, ct);
            log.LogWarning("Database restored from {Source}", sourceLabel);
        }
        catch (InvalidDataException)
        {
            throw new DomainException("BACKUP_INVALID");
        }
        finally
        {
            TryDelete(work);
            Lock.Release();
        }
    }

    private async Task SafeAudit(string action, string detail, CancellationToken ct)
    {
        try { await audit.LogAsync(action, "Backup", detail, userName: SystemContext ? "system" : null, ct: ct); }
        catch (Exception ex) { log.LogError(ex, "Audit write failed for {Action}", action); }
    }

    private void Prune()
    {
        var keep = Math.Max(3, options.Value.BackupRetention);
        foreach (var f in new DirectoryInfo(BackupDirectory).GetFiles("atad-*.zip").Where(f => BackupName().IsMatch(f.Name)).OrderByDescending(f => f.Name).Skip(keep))
            f.Delete();
    }

    private static async Task CopyLimitedAsync(Stream src, Stream dst, long limit, CancellationToken ct)
    {
        var buf = new byte[81920];
        long total = 0;
        int n;
        while ((n = await src.ReadAsync(buf, ct)) > 0)
        {
            if ((total += n) > limit) throw new DomainException("BACKUP_TOO_LARGE");
            await dst.WriteAsync(buf.AsMemory(0, n), ct);
        }
    }

    private static async Task<string> HashAsync(string file, CancellationToken ct)
    {
        await using var fs = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(fs, ct));
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed record Manifest(int Version, DateTime CreatedUtc, Dictionary<string, string> Sha256);
}

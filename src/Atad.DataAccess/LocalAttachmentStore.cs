using Atad.Domain.Abstractions;

namespace Atad.DataAccess;

/// <summary>Stores attachment bytes under {DataDirectory}/attachments with server-generated names only.</summary>
public sealed class LocalAttachmentStore : IAttachmentStore
{
    public string Root { get; }

    public LocalAttachmentStore(StorageOptions storage)
    {
        Root = Path.GetFullPath(Path.Combine(storage.DataDirectory, "attachments"));
        Directory.CreateDirectory(Root);
    }

    /// <summary>Path-traversal guard: only [A-Za-z0-9.-] names, and the final path must stay inside Root.</summary>
    public string SafePath(string storedName)
    {
        if (string.IsNullOrWhiteSpace(storedName) || storedName.Length > 80 || storedName.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) || storedName.Contains(".."))
            throw new ArgumentException("Invalid stored file name.");
        var full = Path.GetFullPath(Path.Combine(Root, storedName));
        if (!full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Invalid stored file name.");
        return full;
    }

    public async Task SaveAsync(string storedName, Stream content, CancellationToken ct)
    {
        var path = SafePath(storedName);
        await using var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await content.CopyToAsync(fs, ct);
    }

    public Stream? OpenRead(string storedName)
    {
        var path = SafePath(storedName);
        return File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
    }

    public void Delete(string storedName)
    {
        var path = SafePath(storedName);
        if (File.Exists(path)) File.Delete(path);
    }
}

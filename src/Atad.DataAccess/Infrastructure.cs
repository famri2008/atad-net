using Atad.Domain.Abstractions;
using Atad.Domain.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Atad.DataAccess;

/// <summary>Storage configuration (section "Storage"). Connection string comes from ConnectionStrings:Atad or is derived from DataDirectory.</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";
    /// <summary>"Sqlite" (default, portable) or "SqlServer".</summary>
    public string Provider { get; set; } = "Sqlite";
    /// <summary>Root for atad.db, attachments/, backups/, keys/, logs/. Relative paths resolve against the app folder.</summary>
    public string DataDirectory { get; set; } = "data";
    public bool IsSqlite => string.Equals(Provider, "Sqlite", StringComparison.OrdinalIgnoreCase);
}

internal sealed class EfTransaction(IDbContextTransaction? tx) : ITransaction
{
    public Task CommitAsync(CancellationToken ct) => tx?.CommitAsync(ct) ?? Task.CompletedTask;
    public ValueTask DisposeAsync() => tx?.DisposeAsync() ?? ValueTask.CompletedTask;
}

internal sealed class UnitOfWork(AtadDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct) => db.SaveChangesAsync(ct);

    public async Task<ITransaction> BeginTransactionAsync(CancellationToken ct)
        => db.Database.CurrentTransaction is not null
            ? new EfTransaction(null)               // nested: the outer scope commits
            : new EfTransaction(await db.Database.BeginTransactionAsync(ct));

    public async Task<int> NextSequenceAsync(string key, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var seq = await db.Sequences.FirstOrDefaultAsync(x => x.Key == key, ct);
            if (seq is null) { seq = new Sequence { Key = key, Value = 0 }; db.Sequences.Add(seq); }
            seq.Value++;
            try { await db.SaveChangesAsync(ct); return seq.Value; }
            catch (DbUpdateException) when (attempt < 5)
            {
                db.Entry(seq).State = EntityState.Detached;   // concurrent increment: reload and retry
            }
        }
    }
}

/// <summary>
/// Writes an audit row for every data mutation (entity, key, action, changed column names — never values,
/// so secrets/PII such as password hashes are not copied into the log).
/// </summary>
public sealed class AuditSaveChangesInterceptor(ICurrentUser user, IClock clock) : SaveChangesInterceptor
{
    private static readonly HashSet<string> SensitiveColumns = new(StringComparer.OrdinalIgnoreCase)
        { "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "PhoneNumber", "Email", "NormalizedEmail" };

    private List<(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry Entry, string Action, string Cols)>? _pending;
    private bool _writing;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default)
    {
        Capture(e.Context);
        return base.SavingChangesAsync(e, result, ct);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result)
    {
        Capture(e.Context);
        return base.SavingChanges(e, result);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e, int result, CancellationToken ct = default)
    {
        if (Flush(e.Context)) await e.Context!.SaveChangesAsync(ct);
        _writing = false;
        return await base.SavedChangesAsync(e, result, ct);
    }

    public override int SavedChanges(SaveChangesCompletedEventData e, int result)
    {
        if (Flush(e.Context)) e.Context!.SaveChanges();
        _writing = false;
        return base.SavedChanges(e, result);
    }

    private void Capture(DbContext? ctx)
    {
        if (ctx is null || _writing) return;
        _pending = ctx.ChangeTracker.Entries()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                        && x.Entity is not AuditEntry && x.Entity is not Sequence
                        && !x.Metadata.ClrType.Name.StartsWith("IdentityUserToken", StringComparison.Ordinal))
            .Select(x => (x, x.State.ToString().ToUpperInvariant(),
                x.State == EntityState.Modified
                    ? string.Join(",", x.Properties.Where(p => p.IsModified && !SensitiveColumns.Contains(p.Metadata.Name)).Select(p => p.Metadata.Name))
                    : ""))
            .ToList();
    }

    private bool Flush(DbContext? ctx)
    {
        if (ctx is null || _writing || _pending is not { Count: > 0 }) return false;
        foreach (var (entry, action, cols) in _pending)
        {
            var key = entry.Metadata.FindPrimaryKey()?.Properties.Select(p => entry.Property(p.Name).CurrentValue?.ToString()).FirstOrDefault();
            ctx.Add(new AuditEntry
            {
                At = clock.UtcNow,
                UserName = user.IsAuthenticated ? user.UserName : "system",
                Action = "DATA." + (action == "ADDED" ? "INSERT" : action == "MODIFIED" ? "UPDATE" : "DELETE"),
                Entity = entry.Metadata.ClrType.Name,
                EntityId = key,
                Details = cols.Length > 0 ? ("cols=" + cols)[..Math.Min(1000, cols.Length + 5)] : null,
                IpAddress = user.IpAddress,
            });
        }
        _pending = null;
        _writing = true;
        return true;
    }
}

/// <summary>Provider-specific maintenance (migrations, online backup, integrity check, restore).</summary>
public interface IDatabaseMaintenance
{
    bool SupportsFileBackup { get; }
    Task MigrateAsync(CancellationToken ct = default);
    Task BackupToFileAsync(string destinationFile, CancellationToken ct = default);
    Task<string> IntegrityCheckAsync(string databaseFile, CancellationToken ct = default);
    Task RestoreFromFileAsync(string sourceFile, CancellationToken ct = default);
    Task<bool> CanConnectAsync(CancellationToken ct = default);
}

internal sealed class DatabaseMaintenance(AtadDbContext db, StorageOptions storage) : IDatabaseMaintenance
{
    public bool SupportsFileBackup => storage.IsSqlite;
    public Task MigrateAsync(CancellationToken ct) => db.Database.MigrateAsync(ct);
    public Task<bool> CanConnectAsync(CancellationToken ct) => db.Database.CanConnectAsync(ct);

    private string LiveConnectionString => db.Database.GetConnectionString()
        ?? throw new InvalidOperationException("No connection string.");

    public Task BackupToFileAsync(string destinationFile, CancellationToken ct)
    {
        EnsureSqlite();
        // SQLite online backup API: consistent snapshot while the application keeps running.
        using var src = new SqliteConnection(LiveConnectionString);
        using var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destinationFile, Pooling = false }.ToString());
        src.Open(); dst.Open();
        src.BackupDatabase(dst);
        return Task.CompletedTask;
    }

    public Task<string> IntegrityCheckAsync(string databaseFile, CancellationToken ct)
    {
        EnsureSqlite();
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = databaseFile, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check;";
        return Task.FromResult(Convert.ToString(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) ?? "unknown");
    }

    public async Task RestoreFromFileAsync(string sourceFile, CancellationToken ct)
    {
        EnsureSqlite();
        SqliteConnection.ClearAllPools();
        using (var src = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = sourceFile, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        using (var dst = new SqliteConnection(LiveConnectionString))
        {
            src.Open(); dst.Open();
            src.BackupDatabase(dst);           // page-level copy into the live database
        }
        SqliteConnection.ClearAllPools();
        await db.Database.MigrateAsync(ct);   // bring an older backup up to the current schema
    }

    private void EnsureSqlite()
    {
        if (!storage.IsSqlite)
            throw new NotSupportedException("File-level backup is only available for SQLite. Use native SQL Server BACKUP DATABASE.");
    }
}

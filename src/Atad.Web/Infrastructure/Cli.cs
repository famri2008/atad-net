using Atad.Business.Services;
using Atad.DataAccess.Identity;
using Atad.DataAccess.Seed;
using Atad.Domain.Security;
using Microsoft.AspNetCore.Identity;

namespace Atad.Web.Infrastructure;

/// <summary>Maintenance commands run by scripts/ (cross-platform replacements for BACKUP-DATA.bat, RESTORE-DATA.bat, first-run setup).</summary>
public static class Cli
{
    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        using var scope = app.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Atad.Cli");
        try
        {
            switch (args[0])
            {
                case "migrate":
                    await sp.GetRequiredService<DatabaseInitializer>().InitializeAsync();
                    Console.WriteLine("OK: database migrated / initialized.");
                    return 0;

                case "backup":
                {
                    await sp.GetRequiredService<DatabaseInitializer>().InitializeAsync();
                    var svc = sp.GetRequiredService<BackupService>();
                    svc.SystemContext = true;
                    var outIdx = Array.IndexOf(args, "--out");
                    var info = await svc.CreateAsync(null, outIdx > 0 && outIdx + 1 < args.Length ? args[outIdx + 1] : null);
                    Console.WriteLine($"OK: {info.Name} ({info.Size:N0} bytes)");
                    return 0;
                }

                case "restore":
                {
                    if (args.Length < 2 || !File.Exists(args[1])) { Console.Error.WriteLine("usage: restore <backup.zip>"); return 1; }
                    await sp.GetRequiredService<DatabaseInitializer>().InitializeAsync();
                    var svc = sp.GetRequiredService<BackupService>();
                    svc.SystemContext = true;
                    await using var fs = File.OpenRead(args[1]);
                    await svc.RestoreAsync(fs, Path.GetFileName(args[1]));
                    Console.WriteLine("OK: restored. A pre-restore backup was saved in data/backups.");
                    return 0;
                }

                case "create-admin":
                {
                    if (args.Length < 2) { Console.Error.WriteLine("usage: create-admin <username>   (password from ATAD_NEW_ADMIN_PASSWORD or generated)"); return 1; }
                    await sp.GetRequiredService<DatabaseInitializer>().InitializeAsync();
                    var users = sp.GetRequiredService<UserManager<AtadUser>>();
                    var supplied = Environment.GetEnvironmentVariable("ATAD_NEW_ADMIN_PASSWORD");
                    var pwd = string.IsNullOrWhiteSpace(supplied) ? DatabaseInitializer.Generate() : supplied;
                    var u = new AtadUser { UserName = args[1].Trim().ToLowerInvariant(), RoleCode = Roles.Admin, MustChangePassword = true, CreatedAt = DateTime.UtcNow, LockoutEnabled = true, EmailConfirmed = true };
                    var res = await users.CreateAsync(u, pwd);
                    if (!res.Succeeded) { Console.Error.WriteLine("FAILED: " + string.Join("; ", res.Errors.Select(e => e.Code))); return 1; }
                    await users.AddToRoleAsync(u, Roles.Admin);
                    Console.WriteLine(string.IsNullOrWhiteSpace(supplied)
                        ? $"OK: administrator '{u.UserName}' created. One-time password (change at first sign-in): {pwd}"
                        : $"OK: administrator '{u.UserName}' created with the supplied password (change at first sign-in).");
                    return 0;
                }
            }
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Command {Command} failed", args[0]);
            Console.Error.WriteLine($"FAILED: {ex.Message}");
            return 1;
        }
        return 1;
    }
}

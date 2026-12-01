using Atad.DataAccess.Identity;
using Atad.DataAccess.Repositories;
using Atad.DataAccess.Seed;
using Atad.Domain.Abstractions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Atad.DataAccess;

public static class DependencyInjection
{
    /// <summary>Resolves the absolute data folder (relative paths are anchored to the application folder, not the CWD).</summary>
    public static string ResolveDataDirectory(StorageOptions o, string appBase)
        => Path.GetFullPath(Path.IsPathRooted(o.DataDirectory) ? o.DataDirectory : Path.Combine(appBase, o.DataDirectory));

    public static IServiceCollection AddAtadDataAccess(this IServiceCollection services, IConfiguration config, string appBase)
    {
        var storage = config.GetSection(StorageOptions.Section).Get<StorageOptions>() ?? new StorageOptions();
        storage.DataDirectory = ResolveDataDirectory(storage, appBase);
        Directory.CreateDirectory(storage.DataDirectory);
        services.AddSingleton(storage);
        services.Configure<SeedOptions>(config.GetSection(SeedOptions.Section));

        var cs = config.GetConnectionString("Atad");
        services.AddScoped<AuditSaveChangesInterceptor>();

        if (storage.IsSqlite)
        {
            cs = string.IsNullOrWhiteSpace(cs)
                ? new SqliteConnectionStringBuilder { DataSource = Path.Combine(storage.DataDirectory, "atad.db"), ForeignKeys = true }.ToString()
                : cs;
            services.AddDbContext<AtadDbContext, SqliteAtadDbContext>((sp, o) => o
                .UseSqlite(cs, x => x.MigrationsHistoryTable("__EFMigrationsHistory"))
                .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()));
        }
        else
        {
            if (string.IsNullOrWhiteSpace(cs))
                throw new InvalidOperationException("ConnectionStrings:Atad is required when Storage:Provider = SqlServer (set it via environment variable or user secrets).");
            services.AddDbContext<AtadDbContext, SqlServerAtadDbContext>((sp, o) => o
                .UseSqlServer(cs, x => x.EnableRetryOnFailure())
                .AddInterceptors(sp.GetRequiredService<AuditSaveChangesInterceptor>()));
        }

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<ICatalogRepository, CatalogRepository>();
        services.AddScoped<IStockRepository, StockRepository>();
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IRequisitionRepository, RequisitionRepository>();
        services.AddScoped<IAssetRepository, AssetRepository>();
        services.AddScoped<ILotExtensionRepository, LotExtensionRepository>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<IAuditRepository, AuditRepository>();
        services.AddScoped<IDatabaseMaintenance, DatabaseMaintenance>();
        services.AddScoped<DatabaseInitializer>();
        services.AddSingleton<IAttachmentStore, LocalAttachmentStore>();
        return services;
    }

    /// <summary>Wires ASP.NET Core Identity to the EF store.</summary>
    public static IdentityBuilder AddAtadStores(this IdentityBuilder builder) => builder.AddEntityFrameworkStores<AtadDbContext>();
}

/// <summary>Design-time factory so `dotnet ef migrations add --context SqliteAtadDbContext` works without the web host.</summary>
public sealed class SqliteDesignFactory : IDesignTimeDbContextFactory<SqliteAtadDbContext>
{
    public SqliteAtadDbContext CreateDbContext(string[] args)
        => new(new DbContextOptionsBuilder<SqliteAtadDbContext>().UseSqlite("Data Source=design.db").Options);
}

/// <summary>Design-time factory for SQL Server migrations (no server connection is needed to generate them).</summary>
public sealed class SqlServerDesignFactory : IDesignTimeDbContextFactory<SqlServerAtadDbContext>
{
    public SqlServerAtadDbContext CreateDbContext(string[] args)
        => new(new DbContextOptionsBuilder<SqlServerAtadDbContext>().UseSqlServer("Server=.;Database=AtadDesign;Trusted_Connection=True;TrustServerCertificate=True").Options);
}

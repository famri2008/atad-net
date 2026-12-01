using Atad.Business.Common;
using Atad.Business.Services;
using Atad.DataAccess;
using Atad.Domain.Abstractions;
using Atad.Domain.Enums;
using Atad.Domain.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Atad.Business;

public sealed record DashboardView(int Warehouses, int StockLines, int DraftDocuments, int PendingRequisitions, BandSummary ShelfLife, BandSummary Calibration);

public sealed class DashboardService(ScopeService scope, DocumentService documents, RequisitionService requisitions,
    ShelfLifeService shelfLife, CalibrationService calibration, ICurrentUser user)
{
    public async Task<DashboardView> GetAsync(CancellationToken ct = default)
    {
        Guard.Require(user, Permissions.View);
        var wh = await scope.WarehousesAsync(ct);
        var stock = await documents.StockAsync(null, null, new PageRequest(1, 1), ct);
        var drafts = (await documents.ListAsync(null, new PageRequest(1, 500), ct)).Rows.Count(d => d.Status == DocumentStatus.Draft);
        var pending = (await requisitions.ListAsync(RequisitionStatus.Submitted, new PageRequest(1, 1), ct)).Total;
        var (_, sl) = await shelfLife.SearchAsync(null, null, null, null, ct);
        var (_, cal) = await calibration.SearchAsync(null, null, ct);
        return new DashboardView(wh.Count, stock.Total, drafts, pending, sl, cal);
    }
}

public static class DependencyInjection
{
    /// <summary>Registers business services and (transitively) the data-access layer. The Web layer calls only this.</summary>
    public static IServiceCollection AddAtadBusiness(this IServiceCollection services, IConfiguration config, string appBase)
    {
        services.AddAtadDataAccess(config, appBase);
        services.Configure<AtadOptions>(config.GetSection(AtadOptions.Section));
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<ScopeService>();
        services.AddScoped<AuditService>();
        services.AddScoped<AttachmentService>();
        services.AddScoped<CatalogService>();
        services.AddScoped<OrganizationService>();
        services.AddScoped<DocumentService>();
        services.AddScoped<RequisitionService>();
        services.AddScoped<ShelfLifeService>();
        services.AddScoped<CalibrationService>();
        services.AddScoped<UserService>();
        services.AddScoped<BackupService>();
        services.AddScoped<DashboardService>();
        return services;
    }
}

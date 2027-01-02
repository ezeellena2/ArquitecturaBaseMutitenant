using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Reports;

/// <summary>Registra el <c>DatasetSource</c> de un área: su definición para el validador y su consulta base para el motor.</summary>
internal static class ReportsRegistration
{
    /// <summary>Los datasets del núcleo. Los de un módulo los registra el módulo.</summary>
    internal static IServiceCollection AddCoreReportDatasets(this IServiceCollection services) => services
        .AddReportDataset<Persistence.Readers.MemberDatasetSource>()
        .AddReportDataset<Persistence.Readers.AuditEntryDatasetSource>()
        .AddReportDataset<Persistence.Readers.PlatformOrganizationDatasetSource>();

    /// <summary>Una sola instancia por alcance hace de <see cref="IReportDatasetSource"/> y de <see cref="IReportDatasetQuery"/>.</summary>
    internal static IServiceCollection AddReportDataset<TSource>(this IServiceCollection services)
        where TSource : class, IReportDatasetSource, IReportDatasetQuery
    {
        services.AddScoped<TSource>();
        services.AddScoped<IReportDatasetSource>(provider => provider.GetRequiredService<TSource>());
        services.AddScoped<IReportDatasetQuery>(provider => provider.GetRequiredService<TSource>());
        return services;
    }
}

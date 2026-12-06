using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Reports;

/// <summary>Registra el <c>DatasetSource</c> de un área: su definición para el validador y su consulta base para el motor.</summary>
internal static class ReportsRegistration
{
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

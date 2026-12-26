using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Registra el ejecutor que abre un scope DI y entra al tenant para un trabajo en segundo plano, que los workers usan antes de tocar datos
/// privados, y el que borra una cuenta paso a paso.
/// </summary>
internal static class BackgroundJobsRegistration
{
    public static IServiceCollection AddBackgroundJobs(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<TenantJobRunner>();
        services.AddScoped<IAccountDeletionRunner, AccountDeletionRunner>();
        return services;
    }
}

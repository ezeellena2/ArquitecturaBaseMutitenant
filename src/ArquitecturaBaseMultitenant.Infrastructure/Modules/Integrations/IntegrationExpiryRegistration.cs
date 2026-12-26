using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;

/// <summary>Registra la consulta de credenciales por vencer, quien repone sus avisos al arrancar y la limpieza diaria de comentarios.</summary>
internal static class IntegrationExpiryRegistration
{
    internal static IServiceCollection AddIntegrationExpiry(this IServiceCollection services)
    {
        services.AddScoped<IIntegrationCredentialExpiryRepository, IntegrationCredentialExpiryRepository>();
        services.AddScoped<IBackgroundSafetyNetParticipant, IntegrationCredentialExpirySafetyNetParticipant>();
        services.AddScheduledJob<IntegrationFeedbackRetentionJob>();
        return services;
    }
}

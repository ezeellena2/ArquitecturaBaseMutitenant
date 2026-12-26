using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;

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

using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>El interruptor de esta copia controla el consumo. La escritura siempre necesita guardar el turno.</summary>
internal static class HelpdeskSyncRegistration
{
    internal static void AddHelpdeskSyncInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IHelpdeskSyncRepository, HelpdeskSyncRepository>();
        services.AddSingleton<IHelpdeskWebhookReader, HelpdeskWebhookReader>();
        services.AddOrganizationTurn<SyncHelpdeskRequests>();
        services.AddQueuedMessageListener(HelpdeskFeature.Key, 2, static provider =>
            provider.GetRequiredService<HelpdeskAvailability>().IsEnabled
            && provider.GetRequiredService<IOptions<HelpdeskOptions>>().Value.SyncWorkerEnabled);
        services.AddScoped<IBackgroundSafetyNetParticipant, HelpdeskSafetyNetParticipant>();
        services.AddScheduledJob<HelpdeskDailyJob>();
    }
}

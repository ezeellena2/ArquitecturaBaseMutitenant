using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>Registra el outbox, su puerto de drenaje por señal y sus trabajos recurrentes de retención y rescate.</summary>
internal static class MessagingRegistration
{
    internal static IServiceCollection AddMessaging(this IServiceCollection services, IConfiguration configuration,
        IHostEnvironment? _ = null)
    {
        services.AddScoped<IOutbox, Outbox>();
        services.AddSingleton<OutboxOrderingKeyHasher>();
        services.AddSingleton<OutboxMetrics>();
        services.AddSingleton<OutboxFairnessCursor>();
        // .NET solo lee shutdownTimeoutSeconds en la raíz: la sección HostOptions de appsettings se enlaza acá, y el
        // validador del outbox compara contra ese mismo apagado. Si el despliegue fija la clave raíz, esa manda: la
        // sección se enlaza solo cuando falta, así no la tapa sin aviso.
        services.AddOptions<HostOptions>().Configure<IConfiguration>((options, root) =>
        {
            if (root["shutdownTimeoutSeconds"] is null)
            {
                root.GetSection("HostOptions").Bind(options);
            }
        });
        services.AddOptions<OutboxOptions>().Configure<IConfiguration, IHostEnvironment>((options, currentConfiguration, currentEnvironment) =>
        {
            if (currentEnvironment.IsEnvironment("Testing")
                && currentConfiguration[$"{OutboxOptions.SectionName}:{nameof(OutboxOptions.DrainInBackground)}"] is null)
            {
                options.DrainInBackground = false;
            }
        });
        services.AddSingleton<IValidateOptions<OutboxOptions>, OutboxOptionsValidator>();
        services.AddScoped<OutboxSettlementNotifier>();
        services.AddScoped<IOutboxDispatchStore, OutboxDispatchStore>();
        services.AddScoped<IOutboxRetentionRepository, OutboxRetentionRepository>();
        services.AddScoped<OutboxDeliveryProcessor>();
        services.AddSingleton<OutboxDrain>();
        services.AddSingleton<IOutboxDrain>(provider => provider.GetRequiredService<OutboxDrain>());
        // Una copia con el drenaje apagado devuelve la señal a la cola para las que drenan, en vez de confirmarla sin drenar.
        services.AddQueuedMessageCopySwitch<DrainOutbox>(
            static provider => provider.GetRequiredService<IOptions<OutboxOptions>>().Value.DrainInBackground);
        // El drenaje espera al correo y a Meta: va en su cola, fuera de work (KAN-694). DrainGate deja uno por copia.
        services.AddQueuedMessageListener(CoreQueueNames.Outbox, maxParallelMessages: 1,
            static provider => provider.GetRequiredService<IOptions<OutboxOptions>>().Value.DrainInBackground);
        if (DatabaseConnections.IsConfigured(configuration))
        {
            services.AddScheduledJob<OutboxRetentionJob>();
            services.AddScoped<IBackgroundSafetyNetParticipant, OutboxSafetyNetParticipant>();
        }
        return services;
    }
}

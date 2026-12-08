using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>Registra el outbox y su despacho periódico. En Testing deja el despacho bajo control del test para evitar carreras con el worker.</summary>
internal static class MessagingRegistration
{
    internal static IServiceCollection AddMessaging(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment)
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
        services.AddSingleton<IValidateOptions<OutboxOptions>, OutboxOptionsValidator>();
        services.AddScoped<IOutboxDispatchStore, OutboxDispatchStore>();
        services.AddScoped<IOutboxRetentionRepository, OutboxRetentionRepository>();
        services.AddScoped<OutboxDeliveryProcessor>();
        services.AddSingleton<OutboxDrain>();
        services.AddSingleton<IOutboxDrain>(provider => provider.GetRequiredService<OutboxDrain>());
        // El host de pruebas despacha explícitamente para verificar locks y reintentos sin carreras.
        if (DatabaseConnections.IsConfigured(configuration))
        {
            services.AddScheduledJob<OutboxRetentionJob>();
            if (!environment.IsEnvironment("Testing"))
            {
                services.AddHostedService<OutboxDispatcher>();
            }
        }
        return services;
    }
}

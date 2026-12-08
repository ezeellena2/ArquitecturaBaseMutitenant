using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Cada minuto manda las difusiones que ya tienen que salir o retira de la cola lo pausado, cancelado o con módulo apagado,
/// descubriendo primero en una sola consulta las organizaciones con trabajo pendiente (ADR 0076 §5, KAN-420). Se apaga cuando
/// la instalación no procesa en segundo plano (las pruebas llaman <see cref="RunOnceAsync"/> a mano).
/// </summary>
internal sealed class WhatsAppBroadcastJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock) : IScheduledJob
{
    /// <summary>Tandas por organización y vuelta: el resto sale en la vuelta siguiente.</summary>
    private const int MaxBatchesPerRun = 20;

    public static string Id => "whatsapp.broadcast";

    public static string Cron => "*/5 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (options.Value.ProcessInboundInBackground && await keyRings.AllMatchAsync(cancellationToken))
        {
            await RunOnceAsync(cancellationToken);
        }
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> dueBroadcastOrganizations;
        await using (var scope = scopes.CreateAsyncScope())
        {
            dueBroadcastOrganizations = await scope.ServiceProvider.GetRequiredService<IWhatsAppChannelReader>()
                .ListOrganizationIdsWithDueBroadcastsAsync(clock.GetUtcNow().UtcDateTime, ct);
        }

        if (dueBroadcastOrganizations.Count == 0) return;

        await tenants.RunAsync(dueBroadcastOrganizations, static async (provider, token) =>
        {
            var dispatch = provider.GetRequiredService<IWhatsAppBroadcastDispatchService>();
            for (var pauseBatch = 0; pauseBatch < MaxBatchesPerRun; pauseBatch++)
            {
                if ((await dispatch.PauseNextAsync(token)) is not { IsSuccess: true, Value: true }) break;
            }

            for (var sendBatch = 0; sendBatch < MaxBatchesPerRun; sendBatch++)
            {
                if ((await dispatch.DispatchNextAsync(token)) is not { IsSuccess: true, Value: true }) break;
            }
        }, ct);
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

/// <summary>
/// Rescate por minuto de la cola durable de entrada de WhatsApp (ADR 0076 §5, KAN-423): si esta réplica procesa en segundo
/// plano, su anillo coincide y hay alguna fila reclamable, encola <c>DrainWhatsAppInbound</c>. En reposo hace una sola
/// consulta de lectura sin abrir transacción ni emitir registros informativos.
/// </summary>
internal sealed partial class WhatsAppInboundRescueJob(
    IServiceScopeFactory scopes,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock,
    ILogger<WhatsAppInboundRescueJob> logger) : IScheduledJob
{
    public static string Id => "whatsapp.inbound-rescue";

    public static string Cron => "* * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!options.Value.ProcessInboundInBackground || !await keyRings.AllMatchAsync(cancellationToken))
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        if (!scope.ServiceProvider.GetServices<IWhatsAppInboundConsumer>().Any())
        {
            return;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!await scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRepository>().HasClaimableInboundAsync(nowUtc, cancellationToken))
        {
            return;
        }

        var enqueued = await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundDrainService>().EnqueueSignalAsync(cancellationToken);
        if (enqueued.IsFailure)
        {
            LogRescueFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp inbound rescue failed: {Failure}.")]
    private static partial void LogRescueFailed(ILogger logger, string failure);
}

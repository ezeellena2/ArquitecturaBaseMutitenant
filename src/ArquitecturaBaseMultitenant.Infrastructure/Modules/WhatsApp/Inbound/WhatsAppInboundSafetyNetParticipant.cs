using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

/// <summary>
/// Participante de la red de seguridad para la cola durable de entrada de WhatsApp (ADR 0076 §5, KAN-423 y KAN-472): si esta
/// réplica procesa en segundo plano, su anillo coincide y hay alguna fila reclamable, encola <c>DrainWhatsAppInbound</c>. En reposo
/// ejecuta una única consulta de lectura sin abrir transacción ni emitir registros informativos.
/// </summary>
internal sealed partial class WhatsAppInboundSafetyNetParticipant(
    IServiceScopeFactory scopes,
    IOptions<WhatsAppOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    TimeProvider clock,
    ILogger<WhatsAppInboundSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        _ = startedAtUtc;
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
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp inbound safety net wakeup failed: {Failure}.")]
    private static partial void LogFailed(ILogger logger, string failure);
}

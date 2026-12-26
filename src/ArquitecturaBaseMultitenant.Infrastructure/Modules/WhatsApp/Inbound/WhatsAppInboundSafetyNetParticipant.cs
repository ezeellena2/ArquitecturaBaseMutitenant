using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

/// <summary>
/// Recupera una entrada vencida o programa el vencimiento de la primera reserva. Al arrancar deja además otra vuelta para lo de una
/// organización en pausa, por si su señal se perdió con las colas. El receptor verifica las claves antes de consumir el aviso, incluso si
/// esta copia todavía no puede procesarlo.
/// </summary>
internal sealed partial class WhatsAppInboundSafetyNetParticipant(
    IServiceScopeFactory scopes,
    IOptions<WhatsAppOptions> options,
    TimeProvider clock,
    ILogger<WhatsAppInboundSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        // La copia elegida para despertar el trabajo puede no ser la que consume la señal.
        if (startedAtUtc is null && !options.Value.ProcessInboundInBackground)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        if (!scope.ServiceProvider.GetServices<IWhatsAppInboundConsumer>().Any())
        {
            return;
        }

        var messages = scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRepository>();
        var settings = scope.ServiceProvider.GetRequiredService<IWhatsAppInboundSettings>();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // Lo de una pausa (E10-H, K1) vence dentro de una vuelta: mirando solo lo vencido no se ve.
        DateTime[] moments = startedAtUtc is null ? [nowUtc] : [nowUtc, nowUtc + settings.PauseDelay + settings.PauseClockMargin];
        var wakeups = new HashSet<DateTime>();
        foreach (var moment in moments)
        {
            if (await messages.FindInboundWakeupAsync(moment, cancellationToken) is { } wakeup) wakeups.Add(wakeup);
        }

        foreach (var wakeup in wakeups)
        {
            var enqueued = await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundDrainService>()
                .EnqueueSignalAsync(wakeup - nowUtc, cancellationToken);
            if (enqueued.IsFailure)
            {
                LogFailed(logger, enqueued.Error.Code);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp inbound safety net wakeup failed: {Failure}.")]
    private static partial void LogFailed(ILogger logger, string failure);
}

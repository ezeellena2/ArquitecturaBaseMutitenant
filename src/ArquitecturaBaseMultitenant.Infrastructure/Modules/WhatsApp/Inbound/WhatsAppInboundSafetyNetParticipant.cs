using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

/// <summary>
/// Recupera una entrada vencida o programa el vencimiento de la primera reserva. Al arrancar deja además otra vuelta si algo espera una
/// hora que no llegó, como lo de una organización en pausa (E10-H, K1), por si su señal se perdió con las colas. El receptor verifica las
/// claves antes de consumir el aviso, incluso si esta copia todavía no puede procesarlo.
/// </summary>
internal sealed partial class WhatsAppInboundSafetyNetParticipant(
    IServiceScopeFactory scopes,
    IOptions<WhatsAppOptions> options,
    TimeProvider clock,
    ILogger<WhatsAppInboundSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    /// <summary>Lo que pueden diferir los relojes de la copia que arranca y de la que dejó algo esperando.</summary>
    private static readonly TimeSpan ClockMargin = TimeSpan.FromMinutes(1);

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
        var drain = scope.ServiceProvider.GetRequiredService<IWhatsAppInboundDrainService>();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // PostgreSQL devuelve el instante actual con precisión de microsegundos. Una entrada ya vencida se despierta sin demora.
        if (await messages.FindInboundWakeupAsync(nowUtc, cancellationToken) is { } next)
        {
            await WakeInAsync(next > nowUtc ? next - nowUtc : TimeSpan.Zero);
        }
        if (startedAtUtc is null || !await messages.HasPostponedInboundAsync(nowUtc, cancellationToken)) return;

        // Una sola vuelta, cuando ya se cumplió la espera más larga.
        await WakeInAsync(scope.ServiceProvider.GetRequiredService<IWhatsAppInboundSettings>().PostponeDelay + ClockMargin);

        async Task WakeInAsync(TimeSpan delay)
        {
            var enqueued = await drain.EnqueueSignalAsync(delay, cancellationToken);
            if (enqueued.IsFailure)
            {
                LogFailed(logger, enqueued.Error.Code);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp inbound safety net wakeup failed: {Failure}.")]
    private static partial void LogFailed(ILogger logger, string failure);
}

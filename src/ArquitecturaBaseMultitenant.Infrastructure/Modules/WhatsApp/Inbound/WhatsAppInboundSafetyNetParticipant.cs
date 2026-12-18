using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;

/// <summary>
/// Recupera una entrada vencida o programa el vencimiento de la primera reserva. El receptor verifica las claves
/// antes de consumir el aviso, incluso si esta copia todavía no puede procesarlo.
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

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var next = await scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRepository>().FindInboundWakeupAsync(nowUtc, cancellationToken);
        if (next is null) return;

        var enqueued = await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundDrainService>()
            .EnqueueSignalAsync(next.Value - nowUtc, cancellationToken);
        if (enqueued.IsFailure)
        {
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp inbound safety net wakeup failed: {Failure}.")]
    private static partial void LogFailed(ILogger logger, string failure);
}

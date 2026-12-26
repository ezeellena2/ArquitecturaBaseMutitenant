using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Al arrancar una copia, y cada vez que vuelve RabbitMQ, retoma las difusiones que quedaron sin aviso (trabajo 12): las que atendió la
/// versión anterior durante un despliegue, lo que dejó a medias una copia que se cortó y lo que se perdió con la cola, también lo programado
/// para más adelante. Nunca por reloj.
/// </summary>
internal sealed partial class WhatsAppBroadcastSafetyNetParticipant(
    IServiceScopeFactory scopes,
    ILogger<WhatsAppBroadcastSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        // La vuelta de una hora después ya quedó guardada en la cola al arrancar.
        if (startedAtUtc is null) return;
        await using var scope = scopes.CreateAsyncScope();
        var requested = await scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastTriggerService>()
            .RequestRecoveryAsync(cancellationToken);
        if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp broadcast recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

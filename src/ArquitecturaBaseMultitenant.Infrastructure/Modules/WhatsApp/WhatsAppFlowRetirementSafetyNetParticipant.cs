using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Al arrancar una copia, despierta el retiro de los Flows que quedó sin señal (trabajo 13): lo de antes de que existiera, lo que dejó la
/// versión anterior durante un despliegue y lo que se perdió con la cola de RabbitMQ. Corre una vez por arranque, nunca por reloj.
/// </summary>
internal sealed partial class WhatsAppFlowRetirementSafetyNetParticipant(
    IServiceScopeFactory scopes,
    ILogger<WhatsAppFlowRetirementSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        // La vuelta de una hora después ya quedó guardada en la cola al arrancar.
        if (startedAtUtc is null) return;
        await using var scope = scopes.CreateAsyncScope();
        var requested = await scope.ServiceProvider.GetRequiredService<IWhatsAppFlowDeprecationTriggerService>()
            .RequestRecoveryAsync(cancellationToken);
        if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp Flow retirement recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

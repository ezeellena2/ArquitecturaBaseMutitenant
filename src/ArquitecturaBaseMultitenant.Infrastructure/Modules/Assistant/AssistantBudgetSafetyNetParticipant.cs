using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Al arrancar una copia, despierta los avisos del tope que quedaron sin señal: los de antes de que existiera, los que dejó la versión
/// anterior durante un despliegue y los que se perdieron con la cola de RabbitMQ. Corre una vez por arranque, nunca por reloj.
/// </summary>
internal sealed partial class AssistantBudgetSafetyNetParticipant(
    IServiceScopeFactory scopes,
    ILogger<AssistantBudgetSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        // La vuelta de una hora después ya quedó guardada en la cola al arrancar.
        if (startedAtUtc is null) return;
        await using var scope = scopes.CreateAsyncScope();
        var requested = await scope.ServiceProvider.GetRequiredService<IAssistantBudgetAlertService>().RequestRecoveryAsync(cancellationToken);
        if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Assistant budget notice recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Participante de la red de seguridad para turnos del Asistente (ADR 0076 §4 y §5, KAN-426 y KAN-472): hace una única consulta
/// de lectura y, si hay turnos listos sin terminar (<c>Pending</c> o <c>Running</c> con lease vencido) y la cola dedicada no tiene
/// sobres esperando, vuelve a encolarlos en <c>assistant</c>. En reposo no abre transacción ni emite registros informativos.
/// </summary>
internal sealed partial class AssistantTurnSafetyNetParticipant(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<AssistantTurnSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    private static readonly TimeSpan MinimumAge = TimeSpan.FromMinutes(1);
    private const int BatchSize = AssistantTechnicalLimits.TurnsPerCopy * 10;

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var createdBeforeUtc = startedAtUtc ?? nowUtc - MinimumAge;
        var repository = scope.ServiceProvider.GetRequiredService<IAssistantTurnRepository>();
        var rescuableIds = await repository.ListRescuableIdsAsync(nowUtc, createdBeforeUtc, BatchSize, cancellationToken);
        if (rescuableIds.Count == 0
            || await scope.ServiceProvider.GetRequiredService<QueuedMessageBacklog>().HasWaitingAsync(AssistantModule.TurnQueue, cancellationToken))
        {
            return;
        }

        var enqueued = await scope.ServiceProvider.GetRequiredService<IAssistantTurnExecutionService>()
            .EnqueueRescueAsync(rescuableIds, cancellationToken);
        if (enqueued.IsFailure)
        {
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Assistant turn safety net wakeup failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

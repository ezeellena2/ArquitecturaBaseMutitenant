using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Recupera solo turnos listos sin señal propia. La actividad de otro turno o audio no frena el rescate.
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
        if (rescuableIds.Count == 0)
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

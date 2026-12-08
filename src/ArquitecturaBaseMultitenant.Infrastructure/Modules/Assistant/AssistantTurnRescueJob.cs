using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Rescate por minuto de turnos del Asistente (ADR 0076 §4 y §5, KAN-426): hace una única consulta de lectura y, si hay
/// turnos listos sin terminar (<c>Pending</c> o <c>Running</c> con lease vencido) creados hace más de un minuto, toma
/// hasta <c>TurnsPerCopy × 10</c> y vuelve a encolarlos en <c>assistant</c> desde Plataforma, salvo que la cola ya tenga sobres
/// esperando: así no duplica los turnos que esperan su turno ni llena la cola cuando ninguna copia la consume. En reposo no
/// abre transacción ni emite registros informativos.
/// </summary>
internal sealed partial class AssistantTurnRescueJob(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<AssistantTurnRescueJob> logger) : IScheduledJob
{
    public static string Id => "assistant.turn-rescue";

    public static string Cron => "* * * * *";

    private static readonly TimeSpan MinimumAge = TimeSpan.FromMinutes(1);
    private const int BatchSize = AssistantTechnicalLimits.TurnsPerCopy * 10;

    public async Task RunAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var repository = scope.ServiceProvider.GetRequiredService<IAssistantTurnRepository>();
        var rescuableIds = await repository.ListRescuableIdsAsync(nowUtc, nowUtc - MinimumAge, BatchSize, ct);
        if (rescuableIds.Count == 0
            || await scope.ServiceProvider.GetRequiredService<QueuedMessageBacklog>().HasWaitingAsync(AssistantModule.TurnQueue, ct))
        {
            return;
        }

        var enqueued = await scope.ServiceProvider.GetRequiredService<IAssistantTurnExecutionService>()
            .EnqueueRescueAsync(rescuableIds, ct);
        if (enqueued.IsFailure)
        {
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Assistant turn rescue failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

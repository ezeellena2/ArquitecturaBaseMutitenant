using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// Participante de la red de seguridad para publicaciones de Formularios (ADR 0076 §4 y §5, KAN-427 y KAN-472): hace una única
/// consulta de lectura sobre las publicaciones listas, sin lease vivo y cuya organización tiene <c>forms</c> habilitado, y las
/// vuelve a encolar en <c>forms</c> si la cola dedicada no tiene sobres esperando. En reposo no abre transacción ni emite
/// registros informativos.
/// </summary>
internal sealed partial class FormPublicationSafetyNetParticipant(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<FormPublicationSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    private static readonly TimeSpan MinimumReadyAge = TimeSpan.FromMinutes(1);
    private const int BatchSize = 10;

    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var readyBeforeUtc = startedAtUtc ?? nowUtc - MinimumReadyAge;
        var repository = scope.ServiceProvider.GetRequiredService<IFormPublicationRepository>();
        var rescuableIds = await repository.ListRescuableIdsAsync(nowUtc, readyBeforeUtc, BatchSize, cancellationToken);
        if (rescuableIds.Count == 0
            || await scope.ServiceProvider.GetRequiredService<QueuedMessageBacklog>().HasWaitingAsync(FormsModule.PublicationQueue, cancellationToken))
        {
            return;
        }

        var enqueued = await scope.ServiceProvider.GetRequiredService<IFormPublicationExecutionService>()
            .EnqueueRescueAsync(rescuableIds, cancellationToken);
        if (enqueued.IsFailure)
        {
            LogFailed(logger, enqueued.Error.Code);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Form publication safety net wakeup failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

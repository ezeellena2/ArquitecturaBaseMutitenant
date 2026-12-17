using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// Recupera publicaciones listas sin señal propia y con el módulo habilitado en su organización.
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
        if (rescuableIds.Count == 0)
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

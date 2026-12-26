using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Al arrancar una copia, o cuando vuelve RabbitMQ, deja otra vez el aviso de cada baja pedida y de cada copia retenida (trabajo 2): las que
/// anotó la versión anterior y las que se perdieron con la cola. Una falla de las bajas no frena a las copias, y al final se propaga: si fue
/// la base, hay que repetir la vuelta. Nunca corre por reloj.
/// </summary>
internal sealed partial class AccountDeletionSafetyNetParticipant(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<AccountDeletionSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        if (!await CleanupDrain.RunAllAsync(clock, [Lane(AccountDeletionStage.Account), Lane(AccountDeletionStage.RetainedCopies)],
                exception => ExceptionLog.Write(logger, nameof(AccountDeletionSafetyNetParticipant), exception), cancellationToken))
            CleanupDrain.LogUnfinished(logger, nameof(AccountDeletionSafetyNetParticipant));
    }

    private CleanupLane Lane(AccountDeletionStage stage)
    {
        RetentionCursor? after = null;
        return async ct =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var requested = await scope.ServiceProvider.GetRequiredService<IAccountDeletionTriggerService>().RequestPendingAsync(stage, after, ct);
            if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
            after = requested.IsSuccess ? requested.Value : null;
            return after is not null;
        };
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account deletion recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

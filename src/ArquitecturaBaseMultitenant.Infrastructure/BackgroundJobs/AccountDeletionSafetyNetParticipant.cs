using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Al arrancar una copia, o cuando vuelve RabbitMQ, deja otra vez el aviso de cada baja pedida y de cada copia retenida (trabajo 2): las que
/// anotó la versión anterior y las que se perdieron con la cola. Nunca corre por reloj.
/// </summary>
internal sealed partial class AccountDeletionSafetyNetParticipant(
    IServiceScopeFactory scopes,
    ILogger<AccountDeletionSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        await RequestAsync(AccountDeletionStage.Account, cancellationToken);
        await RequestAsync(AccountDeletionStage.RetainedCopies, cancellationToken);
    }

    private async Task RequestAsync(AccountDeletionStage stage, CancellationToken cancellationToken)
    {
        for (RetentionCursor? after = null; ;)
        {
            await using var scope = scopes.CreateAsyncScope();
            var requested = await scope.ServiceProvider.GetRequiredService<IAccountDeletionTriggerService>()
                .RequestPendingAsync(stage, after, cancellationToken);
            if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
            if (requested.IsFailure || requested.Value is not { } next) return;
            after = next;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account deletion recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

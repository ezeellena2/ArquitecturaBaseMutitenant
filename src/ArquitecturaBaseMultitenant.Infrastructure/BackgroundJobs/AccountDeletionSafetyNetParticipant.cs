using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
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
        await using var scope = scopes.CreateAsyncScope();
        var requested = await scope.ServiceProvider.GetRequiredService<IAccountDeletionTriggerService>().RequestPendingAsync(cancellationToken);
        if (requested.IsFailure) LogFailed(logger, requested.Error.Code);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account deletion recovery failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

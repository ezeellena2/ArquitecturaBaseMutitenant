using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Participante de la red de seguridad para los avisos a la cuenta encontrada por «Recuperar mi cuenta» (ADR 0043, KAN-472).
/// En reposo ejecuta una única lectura sin abrir transacción ni emitir registros informativos.
/// </summary>
internal sealed partial class AccountRecoverySafetyNetParticipant(
    IServiceScopeFactory scopes,
    ILogger<AccountRecoverySafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
    {
        _ = startedAtUtc;
        TimeProvider clock;
        await using (var checkScope = scopes.CreateAsyncScope())
        {
            if (!await checkScope.ServiceProvider.GetRequiredService<IAccountRecoveryRepository>()
                .HasAwaitingAccountNoticeAsync(cancellationToken))
            {
                return;
            }

            clock = checkScope.ServiceProvider.GetRequiredService<TimeProvider>();
        }

        CleanupLane batch = async token =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var notified = await scope.ServiceProvider.GetRequiredService<IAccountRecoveryNoticeService>()
                .NotifyAccountsAsync(token);
            if (notified.IsSuccess) return notified.Value != 0;
            LogFailed(logger, notified.Error.Code);
            return false;
        };
        await CleanupDrain.RunAsync(clock, [batch], cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account recovery safety net failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

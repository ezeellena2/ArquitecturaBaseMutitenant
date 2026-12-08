using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Rescate por minuto de los avisos a la cuenta encontrada por «Recuperar mi cuenta» (ADR 0043 y 0076 §5). El camino
/// principal sale al momento por Wolverine (<c>identity.notify-account-recovery</c>); este trabajo cubre pedidos
/// históricos o cualquier sobre que no hubiera llegado a correr.
/// </summary>
internal sealed partial class AccountRecoveryNoticeJob(
    IServiceScopeFactory scopes,
    ILogger<AccountRecoveryNoticeJob> logger) : IScheduledJob
{
    public static string Id => "identity.account-recovery-notices";

    public static string Cron => "* * * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await using var scope = scopes.CreateAsyncScope();
            var notified = await scope.ServiceProvider.GetRequiredService<IAccountRecoveryNoticeService>()
                .NotifyAccountsAsync(ct);
            if (notified.IsFailure)
            {
                LogFailed(logger, notified.Error.Code);
                break;
            }

            if (notified.Value == 0) break;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Account recovery notices failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}

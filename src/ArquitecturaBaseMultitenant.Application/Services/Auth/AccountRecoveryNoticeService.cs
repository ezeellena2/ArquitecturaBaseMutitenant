using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>
/// Toma los pedidos de «Recuperar mi cuenta» cuyo aviso a la cuenta no se resolvió, avisa a la cuenta encontrada (si la
/// hay) y los marca, en una transacción por tanda. Corre al momento al consumirse <see cref="NotifyAccountRecovery"/> y
/// cada minuto como rescate; su categoría de logs queda en Warning por el rescate periódico.
/// </summary>
internal sealed class AccountRecoveryNoticeService(
    IAccountRecoveryRepository recoveries,
    AccountRecoveryNotifier messenger,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<AccountRecoveryNoticeService> logger) : IAccountRecoveryNoticeService
{
    private const int BatchSize = 50;

    public Task<Result<int>> NotifyAccountsAsync(CancellationToken cancellationToken) =>
        NotifyCoreAsync(cancellationToken);

    public async Task<Result> ConsumeAsync(NotifyAccountRecovery message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var result = await NotifyCoreAsync(ct);
        return result.IsFailure ? result.Error : Result.Success();
    }

    private Task<Result<int>> NotifyCoreAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "NotifyAccountRecoveryAccounts", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<int>>(async ct =>
            {
                var pending = await recoveries.ListAwaitingAccountNoticeAsync(BatchSize, ct);
                var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                foreach (var recovery in pending)
                {
                    if (recovery.UserId is { } userId)
                        await messenger.NotifyAccountAsync(userId, recovery.CreatedAtUtc, ct);
                    recoveries.AddAccountNotice(AccountRecoveryNotice.Complete(recovery.Id, nowUtc));
                }

                return pending.Count;
            }, CommitPolicy.OnSuccess, cancellationToken));
}

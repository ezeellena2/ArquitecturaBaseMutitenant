using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>
/// Consume el aviso de cada baja (<see cref="ProcessAccountDeletion"/>). Una baja nunca queda sin cumplirse: mientras siga pedida, el aviso
/// vuelve, sea porque la tiene otra copia o porque algo falló.
/// </summary>
internal sealed class AccountDeletionTriggerService(
    IAccountDeletionRunner runner,
    IAccountDeletionRepository deletions,
    IConsumerDataRetentionReader retentions,
    IMessageQueue queue,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<AccountDeletionTriggerService> logger) : IAccountDeletionTriggerService
{
    private const int NoticesPerTransaction = 100;

    public Task<Result> ConsumeAsync(ProcessAccountDeletion message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ProcessAccountDeletion", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            var retryAtUtc = message.Stage == AccountDeletionStage.RetainedCopies
                ? await runner.ReplaceRetainedCopiesAsync(message.SubjectId, cancellationToken)
                : await runner.DeleteAccountAsync(message.SubjectId, cancellationToken);
            return retryAtUtc is { } dueUtc
                ? await SendAsync([ProcessAccountDeletion.At(message.Stage, message.SubjectId, dueUtc)], cancellationToken)
                : Result.Success();
        });

    public Task<Result> RequestPendingAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RequestPendingAccountDeletions", async () =>
        {
            ProcessAccountDeletion[] pending =
            [
                .. (await deletions.ListScheduledAsync(cancellationToken))
                    .Select(row => ProcessAccountDeletion.At(AccountDeletionStage.Account, row.UserId, row.ScheduledForUtc)),
                .. (await retentions.ListPendingAsync(cancellationToken))
                    .Select(row => ProcessAccountDeletion.At(AccountDeletionStage.RetainedCopies, row.ConsumerTenantId, row.RetainUntilUtc)),
            ];
            foreach (var notices in pending.Chunk(NoticesPerTransaction))
            {
                var sent = await SendAsync(notices, cancellationToken);
                if (sent.IsFailure) return sent;
            }

            return Result.Success();
        });

    private Task<Result> SendAsync(IReadOnlyCollection<ProcessAccountDeletion> notices, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            foreach (var notice in notices) await queue.SendAtAsync(notice, notice.DueUtc, nowUtc, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken);
}

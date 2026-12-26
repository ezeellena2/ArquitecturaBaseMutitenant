using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>
/// Consume el aviso de cada baja (<see cref="ProcessAccountDeletion"/>). Una baja nunca queda sin cumplirse: mientras siga pedida, siempre hay
/// un aviso guardado para la hora en que le toca.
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
    internal const int PageSize = 100;

    public Task<Result> ConsumeAsync(ProcessAccountDeletion message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ProcessAccountDeletion", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            // Llegó antes de hora: algún reloj está corrido. No se cumple antes de tiempo, y la cola vuelve a probar con sus esperas. Dejar otro
            // aviso saldría con el mismo reloj, y se repetiría sin pausa hasta la hora.
            if (message.DueUtc > clock.GetUtcNow().UtcDateTime) throw Invariant.Broken("A deletion notice arrived before its time: a clock is off.");
            if (message.Stage == AccountDeletionStage.RetainedCopies) await runner.ReplaceRetainedCopiesAsync(message.SubjectId, cancellationToken);
            else await runner.DeleteAccountAsync(message.SubjectId, cancellationToken);
            return Result.Success();
        });

    /// <summary>Ni un día de intentos alcanzó para tomarla, y la baja sigue en pie: queda otro aviso, con su propio día.</summary>
    public Task GiveUpAsync(ProcessAccountDeletion message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RetryAccountDeletionLater", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            var retryAtUtc = clock.GetUtcNow().UtcDateTime + AccountDeletionProcessor.FailureWait;
            return SendAsync([ProcessAccountDeletion.At(message.Stage, message.SubjectId, retryAtUtc > message.DueUtc ? retryAtUtc : message.DueUtc)],
                cancellationToken);
        });

    public Task<Result<RetentionCursor?>> RequestPendingAsync(AccountDeletionStage stage, RetentionCursor? after, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<RetentionCursor?>(logger, clock, "RequestPendingAccountDeletions", async () =>
        {
            var (notices, last) = stage == AccountDeletionStage.RetainedCopies
                ? await ListRetainedCopiesAsync(after, cancellationToken) : await ListAccountsAsync(after, cancellationToken);
            if (last is null) return Result.Success<RetentionCursor?>(null);
            var sent = await SendAsync([.. notices.Distinct()], cancellationToken);
            if (sent.IsFailure) return sent.Error;
            return Result.Success(notices.Count < PageSize ? null : last);
        });

    private async Task<(IReadOnlyList<ProcessAccountDeletion> Notices, RetentionCursor? Last)> ListAccountsAsync(RetentionCursor? after, CancellationToken ct)
    {
        var rows = await deletions.ListScheduledAsync(after, PageSize, ct);
        return ([.. rows.Select(row => ProcessAccountDeletion.At(AccountDeletionStage.Account, row.UserId, row.DueAtUtc))],
            rows.Count == 0 ? null : new RetentionCursor(rows[^1].ScheduledForUtc, rows[^1].UserId));
    }

    private async Task<(IReadOnlyList<ProcessAccountDeletion> Notices, RetentionCursor? Last)> ListRetainedCopiesAsync(RetentionCursor? after,
        CancellationToken ct)
    {
        var rows = await retentions.ListPendingAsync(after, PageSize, ct);
        return ([.. rows.Select(row => ProcessAccountDeletion.At(AccountDeletionStage.RetainedCopies, row.ConsumerTenantId, row.RetryAtUtc ?? row.RetainUntilUtc))],
            rows.Count == 0 ? null : new RetentionCursor(rows[^1].RetainUntilUtc, rows[^1].RetentionId));
    }

    private Task<Result> SendAsync(IReadOnlyCollection<ProcessAccountDeletion> notices, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            foreach (var notice in notices) await queue.SendAtAsync(notice, notice.DueUtc, nowUtc, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken);
}

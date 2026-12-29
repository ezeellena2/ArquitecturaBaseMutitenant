using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Publica primero la revisión en la bandeja. Cada paso posterior relee su propio estado fuera de la transacción
/// del reclamo. Un cambio de revisión vuelve a despertar la fila y el cierre del turno anterior no lo pisa.
/// </summary>
internal sealed class HelpdeskSyncService(IHelpdeskSyncRepository requests, IHelpdeskInboxService inbox,
    IEnumerable<IHelpdeskSyncStep> steps, HelpdeskSyncGuard guard, OrganizationTurnIssuer issuer,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<HelpdeskSyncService> logger) : IHelpdeskSyncService
{
    public Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync<OrganizationTurnItem?>(logger, clock, "ClaimHelpdeskRequest", async () =>
        {
            if (!await guard.IsEnabledAsync(ct)) return null;
            var result = await unitOfWork.ExecuteInTransactionAsync(async token =>
                Result.Success(await requests.ClaimNextDueAsync(nowUtc, claimedUntilUtc, token)), CommitPolicy.OnSuccess, ct);
            return result.Value;
        });

    public Task<OrganizationTurnItemOutcome> ProcessAsync(SyncHelpdeskRequests turn, OrganizationTurnItem item, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, nameof(SyncHelpdeskRequests), async () =>
        {
            if (!Owns(turn) || !await IsCurrentAsync(item, ct)) return OrganizationTurnItemOutcome.Done;
            if ((await inbox.PublishAsync(item.Id, ct)).IsFailure) return OrganizationTurnItemOutcome.RetryLater;
            foreach (var step in steps)
            {
                if (!await IsCurrentAsync(item, ct)) return OrganizationTurnItemOutcome.Done;
                if ((await step.ExecuteAsync(item.Id, ct)).IsFailure) return OrganizationTurnItemOutcome.RetryLater;
            }

            // Si se apagó durante el último paso, la reactivación debe recuperar el pedido.
            if (await guard.IsEnabledAsync(ct)) await SettleAsync(item, null, ct);
            return OrganizationTurnItemOutcome.Done;
        });

    public Task RecordRetryAsync(SyncHelpdeskRequests turn, OrganizationTurnItem item, DateTime? nextAttemptAtUtc, CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "RetryHelpdeskRequest", () =>
            Owns(turn) ? SettleAsync(item, nextAttemptAtUtc ?? clock.GetUtcNow().UtcDateTime.AddHours(1), ct)
                : Task.FromResult(Result.Success()));

    public Task<TimeSpan?> RequeueIfPendingAsync(SyncHelpdeskRequests turn, Guid turnId, Func<DateTime, TimeSpan> delayUntil,
        CancellationToken ct) =>
        OperationLog.RunQuietValueAsync<TimeSpan?>(logger, clock, "RequeueHelpdeskRequests", async () =>
        {
            if (!Owns(turn)) return null;
            await using var send = issuer.Begin<SyncHelpdeskRequests>();
            send.Settle(await unitOfWork.ExecuteInTransactionAsync(token =>
                send.RequeueAsync(turn, turnId, delayUntil, FindNextAsync, (id, _) => new(turn.TenantId, id), token),
                CommitPolicy.OnSuccess, ct));
            return send.Delay;
        });

    public Task<Result> ResumeAsync(CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "ResumeHelpdeskRequests", async () =>
        {
            if (!await guard.IsEnabledAsync(ct)) return Result.Success();
            await using var send = issuer.Begin<SyncHelpdeskRequests>();
            return send.Settle(await unitOfWork.ExecuteInTransactionAsync(token =>
                send.ResumeAsync((id, _) => new(guard.TenantId, id), token), CommitPolicy.OnSuccess, ct));
        });

    private bool Owns(SyncHelpdeskRequests turn) => turn.TenantId is { } id && id == guard.TenantId;

    private async Task<bool> IsCurrentAsync(OrganizationTurnItem item, CancellationToken ct) =>
        item.VersionAtUtc is { } untilUtc && await guard.IsEnabledAsync(ct)
        && await requests.OwnsClaimAsync(item.Id, untilUtc, ct);

    private async Task<DateTime?> FindNextAsync(CancellationToken ct) =>
        await guard.IsEnabledAsync(ct) ? await requests.FindNextDueAtUtcAsync(ct) : null;

    private Task<Result> SettleAsync(OrganizationTurnItem item, DateTime? retryAtUtc, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (item.VersionAtUtc is { } untilUtc && await requests.LockAsync(item.Id, token) is { } request)
                request.SettleSync(untilUtc, retryAtUtc);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
}

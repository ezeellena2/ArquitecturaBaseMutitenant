using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Avanza la lectura de una sola persona y sincroniza sus pestañas al confirmar la transacción.</summary>
internal sealed class HelpdeskSeenService(HelpdeskAccessGuard access, ITenantContext tenant, HelpdeskSeenReceiptPolicy receipts,
    IHelpdeskNoticeRepository repository, ILiveNoticeOutbox outbox, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<HelpdeskSeenService> logger) : IHelpdeskSeenService
{
    public string IssueReceipt(Guid requestId, Guid userId, Guid periodId, long seenRevision) =>
        receipts.Issue(tenant.RequiredTenantId, requestId, userId, periodId, seenRevision);

    public Task<Result> MarkAsync(Guid requestId, long seenRevision, string receipt, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskMarkSeen", async () =>
        {
            var actor = await access.CheckRequesterAsync(ct);
            if (actor.IsFailure) return actor.Error;
            if (receipts.Read(actor.Value, requestId, receipt) is not { } issued) return HelpdeskRequestErrors.NotFound;

            return await unitOfWork.ExecuteInTransactionAsync<Result>(async token =>
            {
                var row = await repository.LockAsync(actor.Value, requestId, token);
                if (row is null) return HelpdeskRequestErrors.NotFound;
                var current = await access.CheckRequesterAsync(token);
                if (current.IsFailure || !actor.Value.SamePeriod(current.Value)) return HelpdeskRequestErrors.NotFound;
                if (seenRevision != issued || issued > row.ConversationRevision) return HelpdeskRequestErrors.SeenAhead;

                if (row.Participant.MarkSeen(issued))
                    outbox.Add(LiveNoticeAddress.User(actor.Value.UserId), new LiveNotice(LiveNoticeKind.Helpdesk, requestId));
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });
}

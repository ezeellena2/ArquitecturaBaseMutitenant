using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Un intento incierto siempre se busca antes de repetir. Una lectura vieja no pisa cambios más nuevos.</summary>
internal sealed class HelpdeskDeliveryService(IHelpdeskSyncRepository requests, ITenantReader tenants,
    IUnitOfWork unit, HelpdeskSyncGuard guard, IPublicOrigin origin, HelpdeskLiveNoticeIssuer notices, HelpdeskHistoryWriter history,
    TimeProvider clock, ILogger<HelpdeskDeliveryService> logger) : IHelpdeskDeliveryService
{
    public Task<Result<HelpdeskDispatch?>> PrepareAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskDispatch?>(logger, clock, "PrepareHelpdeskDelivery", async () =>
        {
            if (guard.TenantId is not { } tenant || !await guard.IsEnabledAsync(ct)
                || await tenants.FindByIdAsync(tenant, ct) is not { } org)
                return Result.Success<HelpdeskDispatch?>(null);
            return await unit.ExecuteInTransactionAsync<Result<HelpdeskDispatch?>>(async token =>
            {
                var row = await requests.LockAsync(id, token);
                if (row is null || row.TenantId != tenant || row.Status == HelpdeskRequestStatus.Deleted
                    || row.JiraId is not null && row.RefreshPendingSinceUtc is null
                    || row.JiraId is null && row.DeliveryState == HelpdeskDeliveryState.Stopped)
                    return Result.Success<HelpdeskDispatch?>(null);

                var target = new HelpdeskTicketTarget(tenant, id);
                HelpdeskTicketDraft? draft = null;
                if (row.DeliveryState == HelpdeskDeliveryState.Pending)
                {
                    if (origin.Value is null || !row.BeginDelivery(clock.GetUtcNow().UtcDateTime))
                        return Error.ServiceUnavailable("Http.ServiceUnavailable", "Support delivery is not available.");
                    draft = new(target, row.Type, row.Title, row.Description, org.Name, row.Screen,
                        row.ScreenPath, row.ApiVersion, row.LastTraceId, origin.Absolute(ReturnUrls.PlatformRequest(id)));
                }
                return Result.Success<HelpdeskDispatch?>(new(target, row.Revision, row.DeliveryState, row.JiraId,
                    draft, row.RefreshPendingSinceUtc is not null));
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> RecordAsync(HelpdeskDispatch work, HelpdeskTicketResult reply, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RecordHelpdeskDelivery", () =>
            unit.ExecuteInTransactionAsync(async token =>
            {
                var row = await requests.LockAsync(work.Target.RequestId, token);
                if (row is not null && row.TenantId == work.Target.OrganizationId && !work.Refresh
                    && reply is { Outcome: HelpdeskTicketOutcome.Linked, JiraId: { } created, JiraKey: { } number }
                    && row.KeepCreatedTicket(created, number, clock.GetUtcNow().UtcDateTime))
                {
                    await notices.ChangedAsync(row, token);
                    return Result.Success();
                }
                if (row is null || row.TenantId != work.Target.OrganizationId || row.Revision != work.Revision
                    || row.DeliveryState != work.State || row.JiraId != work.JiraId) return Result.Success();
                var now = clock.GetUtcNow().UtcDateTime;
                var delay = reply.RetryAfter is { } wait && wait > TimeSpan.Zero ? wait : TimeSpan.FromMinutes(1);
                var due = now.Add(delay);
                if (work.Refresh)
                {
                    if (reply.Outcome == HelpdeskTicketOutcome.Linked && reply.JiraId == row.JiraId
                        && reply.Status is { } status && reply.UpdatedAtUtc is { } changed)
                    {
                        if (reply.Conversation is not { } page || changed < row.JiraUpdatedAtUtc
                            || !MatchesTicket(row, page, status, changed))
                        {
                            row.RetrySync(due);
                            return Result.Success();
                        }
                        var edited = await history.ApplyAsync(row, page, now, token);
                        if (page is { Complete: true, Outcome: HelpdeskTicketOutcome.Linked })
                            edited |= row.ApplyStatus(status, changed);
                        else if (page.Outcome is HelpdeskTicketOutcome.Inaccessible or HelpdeskTicketOutcome.Ambiguous)
                            row.MarkInaccessible();
                        if (row.RefreshPendingSinceUtc is not null) row.RetrySync(due);
                        if (edited) await notices.ChangedAsync(row, token);
                    }
                    else if (reply.Outcome is HelpdeskTicketOutcome.Inaccessible or HelpdeskTicketOutcome.Ambiguous)
                        row.MarkInaccessible();
                    else row.RetrySync(due);
                }
                else
                {
                    ApplyDelivery(row, work, reply, now, due);
                    // La ficha abierta recibe el número sin esperar a que cambie el estado en Jira.
                    if (row.JiraId is not null) await notices.ChangedAsync(row, token);
                }
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    // El historial se pide después del ticket. Si ya cambió, no consumir los hechos del próximo corte.
    private static bool MatchesTicket(HelpdeskRequest row, HelpdeskConversationResult page,
        HelpdeskRequestStatus status, DateTime updatedAtUtc)
    {
        if (!page.Complete || page.Outcome != HelpdeskTicketOutcome.Linked) return true;
        var instant = StoredInstant.Truncate(updatedAtUtc);
        if (instant < row.CreatedAtUtc || instant == row.JiraUpdatedAtUtc && status != row.Status) return false;
        return page.History.Count == 0 || page.History[^1].Status == status && page.History[^1].OccurredAtUtc <= updatedAtUtc;
    }

    private static void ApplyDelivery(HelpdeskRequest row, HelpdeskDispatch work, HelpdeskTicketResult result,
        DateTime now, DateTime due)
    {
        switch (result.Outcome)
        {
            case HelpdeskTicketOutcome.Linked when result.JiraId is { } id && result.JiraKey is { } key:
                row.LinkTicket(id, key, now);
                break;
            case HelpdeskTicketOutcome.Missing when work.Draft is null:
                row.ConfirmMissing(now);
                break;
            case HelpdeskTicketOutcome.Rejected when work.Draft is not null:
                row.DeferDelivery(due, true);
                break;
            case HelpdeskTicketOutcome.Unavailable when work.Draft is not null:
                row.DeferDelivery(due, false);
                break;
            case HelpdeskTicketOutcome.Ambiguous or HelpdeskTicketOutcome.Inaccessible:
                row.StopDelivery();
                break;
            default:
                row.RetrySync(due);
                break;
        }
    }
}

using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La primera respuesta sin acuse conserva el orden del hilo incluso si cambia la copia que atiende el turno.</summary>
internal sealed class HelpdeskOutgoingService(IHelpdeskSyncRepository requests, IHelpdeskMessageRepository messages,
    HelpdeskLiveNoticeIssuer notices, IUnitOfWork unit, TimeProvider clock, ILogger<HelpdeskOutgoingService> logger) : IHelpdeskOutgoingService
{
    public Task<Result<HelpdeskOutgoing?>> PrepareAsync(Guid requestId, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskOutgoing?>(logger, clock, "PrepareHelpdeskComment", () =>
            unit.ExecuteInTransactionAsync<Result<HelpdeskOutgoing?>>(async token =>
            {
                var row = await requests.LockAsync(requestId, token);
                if (!Ready(row) || await messages.NextAsync(requestId, token) is not { } message)
                    return Result.Success<HelpdeskOutgoing?>(null);
                var check = message.DeliveryState == HelpdeskDeliveryState.Uncertain;
                if (!check && !message.RequiresReopening && !message.BeginPost()) return Result.Success<HelpdeskOutgoing?>(null);
                return Result.Success<HelpdeskOutgoing?>(new(new(row!.TenantId, requestId), row.JiraId!, message.Id,
                    message.RequiresReopening, check, message.Text!, message.IsJoin));
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<HelpdeskOutgoing?>> ReopenedAsync(HelpdeskOutgoing sent, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskOutgoing?>(logger, clock, "ReopenedHelpdeskComment", () =>
            unit.ExecuteInTransactionAsync<Result<HelpdeskOutgoing?>>(async token =>
            {
                var row = await requests.LockAsync(sent.Target.RequestId, token);
                if (!Ready(row) || row!.JiraId != sent.JiraId || row.TenantId != sent.Target.OrganizationId
                    || await messages.NextAsync(row.Id, token) is not { RequiresReopening: true } message
                    || message.Id != sent.MessageId) return Result.Success<HelpdeskOutgoing?>(null);
                message.MarkReopened();
                if (!message.BeginPost()) return Result.Success<HelpdeskOutgoing?>(null);
                // El estado cambió en Jira por esta acción. No se espera una señal para mostrarlo.
                row.RequestRefresh(clock.GetUtcNow().UtcDateTime);
                return Result.Success<HelpdeskOutgoing?>(sent with { Reopen = false });
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishAsync(HelpdeskOutgoing sent, HelpdeskTicketResult result, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "FinishHelpdeskComment", () =>
            unit.ExecuteInTransactionAsync<Result>(async token =>
            {
                var row = await requests.LockAsync(sent.Target.RequestId, token);
                if (row is null || row.TenantId != sent.Target.OrganizationId || row.JiraId != sent.JiraId
                    || await messages.NextAsync(row.Id, token) is not { } message || message.Id != sent.MessageId)
                    return Result.Success();
                var now = clock.GetUtcNow().UtcDateTime;
                if (!sent.Reopen && !sent.CheckOnly && result.Outcome is HelpdeskTicketOutcome.Unavailable
                    or HelpdeskTicketOutcome.Inaccessible or HelpdeskTicketOutcome.Rejected)
                    message.DeferUnsent(sent.MessageId);
                if (!sent.Reopen && result is { Outcome: HelpdeskTicketOutcome.Linked, JiraId: { } comment }
                    && message.Acknowledge(sent.MessageId, comment))
                {
                    row.RetrySync(now);
                    // Hasta este aviso la ficha la muestra pendiente a todos los que la tienen abierta, y a su autor no le deja
                    // escribir otra.
                    await notices.ChangedAsync(row, token);
                }
                else if (result.Outcome is HelpdeskTicketOutcome.Inaccessible or HelpdeskTicketOutcome.Ambiguous
                    or HelpdeskTicketOutcome.Rejected)
                {
                    // Insistir no lo arregla. El texto queda guardado y sale cuando Plataforma reanuda el envío.
                    row.MarkInaccessible();
                    await notices.ChangedAsync(row, token);
                }
                else
                {
                    var wait = result.RetryAfter is { } delay && delay > TimeSpan.Zero ? delay : TimeSpan.FromMinutes(1);
                    row.RetrySync(now.Add(wait));
                }
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    private static bool Ready(HelpdeskRequest? row) => row is
    {
        JiraId: not null,
        Status: not HelpdeskRequestStatus.Deleted,
        DeliveryState: HelpdeskDeliveryState.Delivered,
        RefreshPendingSinceUtc: null,
    };
}

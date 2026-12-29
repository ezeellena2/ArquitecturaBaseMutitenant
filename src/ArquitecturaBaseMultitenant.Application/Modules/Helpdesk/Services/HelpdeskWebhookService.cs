using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// La bandeja resuelve el destino fuera de la transacción. El bloqueo del pedido reúne las señales
/// repetidas. Solo una eliminación confirmada y firmada puede cerrar directamente el pedido.
/// </summary>
internal sealed class HelpdeskWebhookService(IHelpdeskWebhookReader reader, IHelpdeskSyncRepository requests,
    IHelpdeskTurnWriter turns, HelpdeskLiveNoticeIssuer notices, ITenantScope scope, ITenantAvailability availability, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<HelpdeskWebhookService> logger) : IHelpdeskWebhookService
{
    public Task<Result> ReceiveAsync(Stream body, string? signature, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ReceiveHelpdeskWebhook", async () =>
        {
            var parsed = await reader.ReadAsync(body, signature, ct);
            if (parsed.IsFailure) return parsed.Error;
            if (parsed.Value is not { } signal) return Result.Success();
            var saved = await ApplyAsync(signal.Change, signal, ct);
            return saved.IsSuccess ? Result.Success() : Result.Failure(saved.Error);
        });

    public Task<Result<bool>> ScheduleRefreshAsync(HelpdeskTicketChange change, CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "ScheduleHelpdeskRefresh", () => ApplyAsync(change, null, ct));

    private async Task<Result<bool>> ApplyAsync(HelpdeskTicketChange change, HelpdeskSignal? signal, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (change.UpdatedAtUtc > nowUtc || change.UpdatedAtUtc.Kind != DateTimeKind.Utc) return Result.Success(false);
        try
        {
            var link = await requests.FindLinkedRequestAsync(change.JiraId, ct);
            if (link is null || link.OrganizationId != change.Target.OrganizationId || link.RequestId != change.Target.RequestId)
                return Result.Success(false);

            if ((await availability.GetAsync(link.OrganizationId, ct)).Rejection is { } paused) return paused;
            using var organization = scope.Enter(link.OrganizationId);
            return await unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                var request = await requests.LockAsync(link.RequestId, token);
                if (request is null || request.JiraId != change.JiraId || signal is not null && request.JiraKey != signal.JiraKey
                    || change.UpdatedAtUtc < request.CreatedAtUtc || change.UpdatedAtUtc <= request.JiraUpdatedAtUtc)
                    return Result.Success(false);

                var changed = signal is { Deleted: true }
                    ? request.ConfirmDeletion(change.UpdatedAtUtc)
                    : request.RequestRefresh(nowUtc);
                if (!changed) return Result.Success(false);
                if (signal is { Deleted: true }) await notices.ChangedAsync(request, token);
                try
                {
                    await turns.SendAsync(token);
                }
                catch (InvalidOperationException ex)
                {
                    return Unavailable(ex);
                }
                return Result.Success(true);
            }, CommitPolicy.OnSuccess, ct);
        }
        catch (Exception ex) when (DatabaseFailure.IsTransient(ex) || ex is ConcurrencyConflictException or TimeoutException)
        {
            return Unavailable(ex);
        }
    }

    private Error Unavailable(Exception exception)
    {
        ExceptionLog.Write(logger, "SaveHelpdeskSignal", exception);
        return Error.ServiceUnavailable("Http.ServiceUnavailable", "Could not persist the support signal.");
    }
}

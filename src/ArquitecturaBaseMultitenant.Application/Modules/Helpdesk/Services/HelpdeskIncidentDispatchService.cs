using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Confirma cada fase en la central sin retener un bloqueo durante la llamada externa.</summary>
internal sealed class HelpdeskIncidentDispatchService(IHelpdeskIncidentDispatchRepository incidents, HelpdeskSyncGuard guard,
    IHelpdeskIncidentProjectionService projection, HelpdeskAvailability availability, IUnitOfWork unit,
    TimeProvider clock, ILogger<HelpdeskIncidentDispatchService> logger)
    : IHelpdeskIncidentDispatchService
{
    /// <summary>De una página de la búsqueda diaria, deja pendientes solo las fallas que cambiaron desde la última vez.</summary>
    public Task<Result<int>> ReportAsync(IReadOnlyList<HelpdeskTicketChange> changes, CancellationToken ct) =>
        OperationLog.RunAsync<int>(logger, clock, "ReportIncidentChanges", () =>
            unit.ExecuteInTransactionAsync<Result<int>>(async token =>
            {
                var updated = changes.ToDictionary(change => change.JiraId, change => change.UpdatedAtUtc, StringComparer.Ordinal);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                return (await incidents.LockLinkedAsync([.. updated.Keys], token))
                    .Count(row => row.RequireReading(updated[row.JiraId!], nowUtc));
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<HelpdeskIncidentDispatch?>> ClaimAsync(Guid incidentId, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskIncidentDispatch?>(logger, clock, "ClaimIncidentDispatch", () =>
            unit.ExecuteInTransactionAsync<Result<HelpdeskIncidentDispatch?>>(async token =>
            {
                var target = new HelpdeskIncidentTarget(guard.TenantId.GetValueOrDefault(), incidentId);
                return await ReserveAsync(target, token);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<HelpdeskIncidentDispatch?>> ClaimPlatformAsync(Guid incidentId, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskIncidentDispatch?>(logger, clock, "ClaimPlatformIncident", () =>
            unit.ExecuteInTransactionAsync(token => ReserveAsync(new(null, incidentId), token), CommitPolicy.OnSuccess, ct));

    public Task<Result<bool>> BeginCreateAsync(HelpdeskIncidentDispatch work, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "BeginIncidentCreate", () =>
            unit.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                var row = await CurrentAsync(work.Target, token);
                return row is not null && work.JiraId is null
                    && row.BeginCreate(work.AttemptId, clock.GetUtcNow().UtcDateTime);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<bool>> BeginReopenAsync(HelpdeskIncidentDispatch work, CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "BeginIncidentReopen", () =>
            unit.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                var row = await CurrentAsync(work.Target, token);
                return row is not null && !work.CheckOnly && row.JiraId == work.JiraId && work.MessageId is { } id
                    && row.ReopenedResolution == work.ReopenedResolution
                    && row.BeginReopen(work.AttemptId, id, clock.GetUtcNow().UtcDateTime);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<HelpdeskIncidentDispatch?>> ObserveAsync(HelpdeskIncidentDispatch work, string jiraId,
        Guid? resolution, DateTime? closedAtUtc, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskIncidentDispatch?>(logger, clock, "ObserveIncidentDispatch", async () =>
        {
            HelpdeskFailureKey? key = null;
            var saved = await unit.ExecuteInTransactionAsync<Result<HelpdeskIncidentDispatch?>>(async token =>
            {
                var row = await CurrentAsync(work.Target, token);
                if (row is null || row.JiraId != work.JiraId || !row.Holds(work.AttemptId, clock.GetUtcNow().UtcDateTime))
                    return Result.Success<HelpdeskIncidentDispatch?>(null);
                if (row.JiraId is null && !await incidents.CanLinkAsync(row.Id, jiraId, token)
                    || !row.Observe(work.AttemptId, jiraId, resolution, closedAtUtc, clock.GetUtcNow().UtcDateTime))
                    return HelpdeskRequestErrors.NotFound;
                if (row.SummaryPending) key = new(row.OrganizationId, row.Fingerprint);
                return Result.Success<HelpdeskIncidentDispatch?>(row.PendingMessageId.HasValue ? Snapshot(row, work.Target) : null);
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure || key is not { } publish) return saved;
            var result = await projection.ProjectAsync(publish, false, false, ct);
            if (result.IsFailure) return result.Error;
            if (result.Value is not { } expected) return saved;
            var confirmed = await projection.ConfirmAsync(expected, ct);
            if (confirmed.IsFailure) return confirmed.Error;
            return saved;
        });

    public Task<Result<HelpdeskIncidentDispatch?>> BeginCommentAsync(HelpdeskIncidentDispatch work, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskIncidentDispatch?>(logger, clock, "BeginIncidentComment", () =>
            unit.ExecuteInTransactionAsync<Result<HelpdeskIncidentDispatch?>>(async token =>
            {
                var row = await CurrentAsync(work.Target, token);
                if (row is null || work.CheckOnly || row.JiraId != work.JiraId || work.MessageId is not { } id
                    || row.ReopenedResolution != work.ReopenedResolution
                    || !row.BeginComment(work.AttemptId, id, clock.GetUtcNow().UtcDateTime))
                    return Result.Success<HelpdeskIncidentDispatch?>(null);
                return Result.Success<HelpdeskIncidentDispatch?>(work);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishAsync(HelpdeskIncidentDispatch work, bool confirmed, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "FinishIncidentDispatch", () =>
            unit.ExecuteInTransactionAsync(async token =>
            {
                var row = await CurrentAsync(work.Target, token);
                if (row is not null && (!confirmed || row.JiraId == work.JiraId && row.ReopenedResolution == work.ReopenedResolution))
                    row.Finish(work.AttemptId, work.MessageId, confirmed, clock.GetUtcNow().UtcDateTime);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    private async Task<Result<HelpdeskIncidentDispatch?>> ReserveAsync(HelpdeskIncidentTarget target, CancellationToken ct)
    {
        var row = await CurrentAsync(target, ct);
        return Result.Success<HelpdeskIncidentDispatch?>(row is not null
            && row.Claim(clock.GetUtcNow().UtcDateTime, TimeSpan.FromMinutes(5)) ? Snapshot(row, target) : null);
    }

    private async Task<HelpdeskIncident?> CurrentAsync(HelpdeskIncidentTarget target, CancellationToken ct)
    {
        if (!target.IsValid || !await EnabledAsync(target, ct)) return null;
        var row = await incidents.LockAsync(target, ct);
        return row?.Id == target.RequestId && row.OrganizationId == target.OrganizationId
            && await EnabledAsync(target, ct) ? row : null;
    }

    private async Task<bool> EnabledAsync(HelpdeskIncidentTarget target, CancellationToken ct) =>
        guard.TenantId == target.OrganizationId && availability.IsEnabled
        && (target.IsPlatform || await guard.IsEnabledAsync(ct)) && guard.TenantId == target.OrganizationId;

    private static HelpdeskIncidentDispatch Snapshot(HelpdeskIncident row, HelpdeskIncidentTarget target) =>
        new(target, row.JiraId, row.AttemptId!.Value, row.Occurrences, row.LastOccurrence(), row.Resolution,
            row.ClosedAtUtc, row.ReopenedResolution, row.PendingMessageId, row.CommentStartedAtUtc.HasValue);
}

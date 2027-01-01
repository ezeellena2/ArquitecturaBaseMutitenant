using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Concilia únicamente el ámbito reservado. La intención durable precede al comentario y el reintento solo lo busca.</summary>
internal sealed class HelpdeskIncidentReconciliationStep(IHelpdeskIncidentDispatchService dispatch, HelpdeskSyncGuard guard,
    IHelpdeskTicketClient tickets, IHelpdeskConversationClient client, IHelpdeskPlatformIncidentClient platform, HelpdeskAvailability availability,
    TimeProvider clock, ILogger<HelpdeskIncidentReconciliationStep> logger,
    IHelpdeskOrganizationIncidentClient? organizationIncidents = null) : IHelpdeskIncidentSyncStep
{
    public Task<Result> ExecuteAsync(Guid incidentId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskIncidentReconcile", async () =>
        {
            if (incidentId == Guid.Empty || !await guard.IsEnabledAsync(ct)) return Result.Success();
            return await ProcessAsync(new(guard.TenantId, incidentId), false, ct);
        });

    public Task<Result> ExecutePlatformAsync(Guid incidentId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskPlatformIncidentReconcile", () =>
            ProcessAsync(new(null, incidentId), true, ct));

    private async Task<Result> ProcessAsync(HelpdeskIncidentTarget target, bool global, CancellationToken ct)
    {
        if (!target.IsValid || target.IsPlatform != global || !await EnabledAsync(target, ct)) return Result.Success();
        var claim = global ? await dispatch.ClaimPlatformAsync(target.RequestId, ct)
            : await dispatch.ClaimAsync(target.RequestId, ct);
        if (claim.IsFailure) return claim.Error;
        if (claim.Value is not { } work || work.Target != target) return Result.Success();

        var id = work.JiraId;
        if (id is null && await EnabledAsync(target, ct))
        {
            var match = await LocateAsync(work, ct);
            if (match.IsFailure) return match.Error;
            if (match.Value.Outcome == HelpdeskTicketOutcome.Linked) id = match.Value.JiraId;
        }
        if (string.IsNullOrWhiteSpace(id) || await ReadAsync(target, id, ct) is not { } history)
            return await dispatch.FinishAsync(work, false, ct);
        return await ObserveAsync(work, id, history, ct);
    }

    private async Task<Result<HelpdeskTicketResult>> LocateAsync(HelpdeskIncidentDispatch work, CancellationToken ct)
    {
        var target = work.Target;
        var match = await FindAsync(target, ct);
        if (match.Outcome != HelpdeskTicketOutcome.Missing || !target.IsPlatform && organizationIncidents is null
            || !await EnabledAsync(target, ct)) return match;

        var allowed = await dispatch.BeginCreateAsync(work, ct);
        if (allowed.IsFailure) return allowed.Error;
        if (!allowed.Value || !await EnabledAsync(target, ct)) return match;
        var created = target.IsPlatform ? await platform.CreateAsync(new(target), ct)
            : await organizationIncidents!.CreateAsync(Organization(target), ct);
        if (created.Outcome == HelpdeskTicketOutcome.Linked || !await EnabledAsync(target, ct)) return created;
        return await FindAsync(target, ct);
    }

    private Task<HelpdeskTicketResult> FindAsync(HelpdeskIncidentTarget target, CancellationToken ct) =>
        target.IsPlatform ? platform.FindAsync(target.Reference, ct)
            : organizationIncidents?.FindAsync(Organization(target), ct) ?? tickets.FindAsync(Organization(target), ct);

    private async Task<Result> ObserveAsync(HelpdeskIncidentDispatch work, string id, HelpdeskIncidentHistory history,
        CancellationToken ct)
    {
        var saved = await dispatch.ObserveAsync(work, id, history.Closed ? history.Resolution : null,
            history.Closed ? history.ClosedAtUtc : null, ct);
        if (saved.IsFailure) return saved.Error;
        if (saved.Value is not { } pending) return Result.Success();
        if (pending.Target != work.Target || pending.JiraId != id || pending.AttemptId != work.AttemptId
            || pending.MessageId is not { } message || message == Guid.Empty)
            return await dispatch.FinishAsync(work, false, ct);
        // También se asienta la lectura en un reintento: otra resolución puede haber reemplazado el pendiente.
        if (pending.CheckOnly || work.CheckOnly && work.MessageId == message)
            return await dispatch.FinishAsync(pending, history.Receipts(message) == 1, ct);
        return await DeliverAsync(pending, id, message, ct);
    }

    private async Task<Result> DeliverAsync(HelpdeskIncidentDispatch work, string id, Guid message, CancellationToken ct)
    {
        // El cierre pudo cambiar mientras se guardaba la intención. No trasladar la acción al episodio nuevo.
        var current = await ReadAsync(work.Target, id, ct);
        if (current is null) return await dispatch.FinishAsync(work, false, ct);
        var count = current.Receipts(message);
        if (count != 0) return await dispatch.FinishAsync(work, count == 1, ct);
        if (current.Resolution is null || current.Resolution != work.ReopenedResolution)
            return await dispatch.FinishAsync(work, false, ct);

        if (current.Closed)
        {
            var first = await dispatch.BeginReopenAsync(work, ct);
            if (first.IsFailure) return first.Error;
            if (!first.Value || !await EnabledAsync(work.Target, ct))
                return await dispatch.FinishAsync(work, false, ct);
            var move = work.Target.IsPlatform
                ? await platform.ReopenAsync(work.Target.Reference, id, message, ct)
                : await client.ReopenAsync(Organization(work.Target), id, message, ct);
            if (move.Outcome is not (HelpdeskTicketOutcome.Linked or HelpdeskTicketOutcome.Uncertain
                or HelpdeskTicketOutcome.Unavailable)) return await dispatch.FinishAsync(work, false, ct);
            current = await ReadAsync(work.Target, id, ct);
            if (current is not { Closed: false } || current.Resolution != work.ReopenedResolution)
                return await dispatch.FinishAsync(work, false, ct);
            count = current.Receipts(message);
            if (count != 0) return await dispatch.FinishAsync(work, count == 1, ct);
        }

        return await CommentAsync(work, id, message, ct);
    }

    private async Task<Result> CommentAsync(HelpdeskIncidentDispatch work, string id, Guid message, CancellationToken ct)
    {
        var text = HelpdeskTexts.Get("Helpdesk.IncidentRecurred", CultureInfo.CurrentUICulture);
        var reservation = await dispatch.BeginCommentAsync(work, ct);
        if (reservation.IsFailure) return reservation.Error;
        if (reservation.Value is not { } owner) return Result.Success();
        if (owner.CheckOnly || owner.MessageId != message || owner.AttemptId != work.AttemptId || owner.Target != work.Target
            || owner.JiraId != id || owner.ReopenedResolution != work.ReopenedResolution || !await EnabledAsync(owner.Target, ct))
            return await dispatch.FinishAsync(work, false, ct);

        var result = owner.Target.IsPlatform
            ? await platform.CommentAsync(owner.Target.Reference, id, message, text, ct)
            : await client.CommentAsync(Organization(owner.Target), id, message, text, ct);
        var confirmed = result.Outcome == HelpdeskTicketOutcome.Linked && !string.IsNullOrWhiteSpace(result.JiraId);
        if (!confirmed) confirmed = (await ReadAsync(owner.Target, id, ct))?.Receipts(message) == 1;
        return await dispatch.FinishAsync(owner, confirmed, ct);
    }

    private async Task<HelpdeskIncidentHistory?> ReadAsync(HelpdeskIncidentTarget target, string id, CancellationToken ct)
    {
        if (!await EnabledAsync(target, ct)) return null;
        var issue = target.IsPlatform ? await platform.ReadAsync(target.Reference, id, ct)
            : await tickets.ReadAsync(Organization(target), id, ct);
        if (issue.Outcome != HelpdeskTicketOutcome.Linked || issue.JiraId != id || !await EnabledAsync(target, ct)) return null;
        var page = target.IsPlatform ? await platform.ReadConversationAsync(target.Reference, id, ct)
            : await client.ReadConversationAsync(Organization(target), id, ct);
        return await EnabledAsync(target, ct) ? HelpdeskIncidentHistory.Read(target, id, issue, page) : null;
    }

    private async Task<bool> EnabledAsync(HelpdeskIncidentTarget target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!target.IsValid || !availability.IsEnabled || guard.TenantId != target.OrganizationId) return false;
        if (!target.IsPlatform && !await guard.IsEnabledAsync(ct)) return false;
        ct.ThrowIfCancellationRequested();
        return guard.TenantId == target.OrganizationId;
    }

    private static HelpdeskTicketTarget Organization(HelpdeskIncidentTarget target) =>
        new(target.OrganizationId ?? throw Invariant.Broken("Organization required."), target.RequestId);
}

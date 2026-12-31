using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Guarda la decisión, su evento y el turno de sincronización juntos y solo sobre la revisión mostrada.</summary>
internal sealed class HelpdeskInterventionWriter(IHelpdeskSyncRepository requests, HelpdeskInterventionGuard guard,
    ISecurityEventRepository events, IRequestInfo info, IHelpdeskTurnWriter turns, IUnitOfWork unit, TimeProvider clock)
{
    internal Task<Result<bool>> ApplyAsync(HelpdeskInterventionGuard.AccessScope scope, HelpdeskInterventionRequest request,
        HelpdeskInterventionMatch? match, CancellationToken ct) =>
        unit.ExecuteInTransactionAsync<Result<bool>>(async token =>
        {
            var ticket = scope.Ticket;
            var row = await requests.LockAsync(ticket.Id, token);
            if (row is null || row.TenantId != ticket.OrganizationId || (row.Visibility == HelpdeskVisibility.Private) != ticket.IsPrivate)
                return HelpdeskRequestErrors.NotFound;
            if (row.Version != request.Version || !row.CanIntervene()) return RequestErrors.ConcurrencyConflict;
            if (match is not null && await requests.FindLinkedRequestAsync(match.JiraId, token) is not null)
                return RequestErrors.ConcurrencyConflict;
            var access = await guard.RecheckAsync(scope, token);
            if (access.IsFailure) return access.Error;
            var now = clock.GetUtcNow().UtcDateTime;
            var before = row.DeliveryState;
            var changed = match is null ? row.ResumeDelivery(now) : row.ResolveDelivery(match.JiraId, match.Key, now);
            if (!changed) return RequestErrors.ConcurrencyConflict;

            var changes = new SecurityEventChanges();
            changes.AddSubject("helpdeskRequest", row.Id);
            changes.AddBoolean("helpdeskPrivate", null, ticket.IsPrivate);
            changes.AddBoolean("helpdeskLinkSelected", null, match is not null);
            changes.AddEnum("helpdeskDeliveryState", before, row.DeliveryState);
            events.Add(SecurityEvent.ForPlatformTenantAccess(scope.Actor, ticket.OrganizationId, request.Reason!, now)
                .WithEvidence(changes, info.IpAddress));
            await turns.SendAsync(token);
            return true;
        }, CommitPolicy.OnSuccess, ct);
}

using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Reclamo del pedido en el ámbito activo. El rescate solo descubre identificadores de organizaciones.</summary>
public interface IHelpdeskSyncRepository
{
    Task<HelpdeskTicketLink?> FindLinkedRequestAsync(string jiraId, CancellationToken ct);
    Task<bool> HasLinksAsync(CancellationToken ct);
    Task<IReadOnlyList<HelpdeskLinkedTicket>> ListLinksAsync(string[] jiraIds, CancellationToken ct);
    Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct);
    Task<bool> OwnsClaimAsync(Guid requestId, DateTime claimedUntilUtc, CancellationToken ct);
    Task<HelpdeskRequest?> LockAsync(Guid requestId, CancellationToken ct);
    Task<DateTime?> FindNextDueAtUtcAsync(CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListOrganizationsAsync(DateTime cutoffUtc, DateTime nowUtc, Guid after, int limit, CancellationToken ct);
}

/// <summary>Únicos datos centrales que necesita la señal antes de entrar a la organización vinculada.</summary>
public sealed record HelpdeskTicketLink(Guid OrganizationId, Guid RequestId);

/// <summary>Datos mínimos para contrastar una página de Jira sin abrir las organizaciones que no tuvieron cambios.</summary>
public sealed record HelpdeskLinkedTicket(string JiraId, HelpdeskTicketTarget Target, DateTime? UpdatedAtUtc)
{
    public override string ToString() => nameof(HelpdeskLinkedTicket);
}

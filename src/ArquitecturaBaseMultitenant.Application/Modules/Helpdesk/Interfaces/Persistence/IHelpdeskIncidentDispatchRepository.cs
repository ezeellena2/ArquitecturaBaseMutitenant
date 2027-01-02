using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Relee la huella bajo el bloqueo que usa la captura y protege el vínculo técnico.</summary>
public interface IHelpdeskIncidentDispatchRepository
{
    Task<HelpdeskIncident?> LockAsync(HelpdeskIncidentTarget target, CancellationToken ct);
    Task<HelpdeskIncident[]> LockLinkedAsync(string[] jiraIds, CancellationToken ct);
    Task<bool> CanLinkAsync(Guid id, string jiraId, CancellationToken ct);
}

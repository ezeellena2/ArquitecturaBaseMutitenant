using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Lectura sin seguimiento dentro del ámbito ya autorizado y auditado.</summary>
public interface IHelpdeskInterventionReader
{
    Task<HelpdeskRequest?> FindAsync(Guid id, CancellationToken ct);
}

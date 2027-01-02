using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>La central descubre el trabajo por lotes. La proyección no lee el diagnóstico para publicarlo.</summary>
public interface IHelpdeskIncidentProjectionRepository
{
    Task<Guid[]> OrganizationsAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct);

    /// <summary>Solo las del ámbito activo. Sin organización, las de Plataforma.</summary>
    Task<HelpdeskIncidentWorkRow[]> DueAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct);
    Task<HelpdeskIncident?> LockAsync(HelpdeskFailureKey key, bool tracking, CancellationToken ct);
    Task ProjectAsync(HelpdeskIncident source, bool withdraw, CancellationToken ct);
    void Remove(HelpdeskIncident source);
}

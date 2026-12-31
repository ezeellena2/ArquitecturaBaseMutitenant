using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>El resumen se lee solo del pedido autorizado. El diagnóstico usa exclusivamente la tabla de Plataforma.</summary>
public interface IHelpdeskFailureReader
{
    Task<HelpdeskFailureRequestRow?> FindSummaryAsync(Guid organizationId, Guid requestId, CancellationToken ct);
    Task<PlatformHelpdeskIncidentsResponse> ListAsync(PlatformHelpdeskIncidentsQuery query, CancellationToken ct);
    Task<HelpdeskFailureRow?> FindIncidentAsync(Guid id, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Consulta las coincidencias del pedido. Solo una lista vacía prueba ausencia. Una lectura no fiable devuelve null.</summary>
public interface IHelpdeskInterventionClient
{
    Task<IReadOnlyList<HelpdeskInterventionMatch>?> FindMatchesAsync(HelpdeskTicketTarget target, CancellationToken ct);
}

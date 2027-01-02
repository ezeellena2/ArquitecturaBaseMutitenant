using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Evita prometer una clasificación que la configuración de Jira impide.</summary>
public interface IHelpdeskClassificationIssueReader
{
    /// <summary>Nulo si se puede clasificar al menos un tipo de pedido o si todavía no hay una conexión comprobada.</summary>
    Task<HelpdeskClassificationIssue?> FindAsync(CancellationToken ct);
}

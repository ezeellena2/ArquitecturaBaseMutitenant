using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Entrega una referencia ya confirmada. La tarea diaria recupera cortes y observa cierres sin otra captura.</summary>
public interface IHelpdeskIncidentAutomation
{
    Task<bool> AfterCommitAsync(HelpdeskFailureKey key, CancellationToken ct);
    Task<bool> ReconcileAsync(CancellationToken ct);
}

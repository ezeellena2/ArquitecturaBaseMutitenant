using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Entrega una referencia ya confirmada. La tarea diaria recupera cortes y observa cierres sin otra captura.</summary>
public interface IHelpdeskIncidentAutomation
{
    Task<bool> AfterCommitAsync(HelpdeskFailureKey key, CancellationToken ct);

    /// <summary>Anota qué fallas cambiaron en Jira según una página de la búsqueda diaria.</summary>
    Task<Result<int>> ReportAsync(IReadOnlyList<HelpdeskTicketChange> changes, CancellationToken ct);

    /// <summary>Procesa solo lo pendiente, hasta agotar el tiempo. Lo que queda sigue anotado para la corrida siguiente.</summary>
    Task<ScheduledJobResult> ReconcileAsync(CancellationToken ct);
}

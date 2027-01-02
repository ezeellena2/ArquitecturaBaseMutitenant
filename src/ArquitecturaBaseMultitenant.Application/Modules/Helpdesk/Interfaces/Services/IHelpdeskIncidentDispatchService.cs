using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Una reserva por incidente. La lectura verificada y el inicio del comentario se confirman antes de salir.</summary>
public interface IHelpdeskIncidentDispatchService
{
    Task<Result<int>> ReportAsync(IReadOnlyList<HelpdeskTicketChange> changes, CancellationToken ct);
    Task<Result<HelpdeskIncidentDispatch?>> ClaimAsync(Guid incidentId, CancellationToken ct);
    Task<Result<HelpdeskIncidentDispatch?>> ClaimPlatformAsync(Guid incidentId, CancellationToken ct);
    Task<Result<bool>> BeginCreateAsync(HelpdeskIncidentDispatch work, CancellationToken ct);
    Task<Result<bool>> BeginReopenAsync(HelpdeskIncidentDispatch work, CancellationToken ct);
    Task<Result<HelpdeskIncidentDispatch?>> ObserveAsync(HelpdeskIncidentDispatch work, string jiraId,
        Guid? resolution, DateTime? closedAtUtc, CancellationToken ct);
    Task<Result<HelpdeskIncidentDispatch?>> BeginCommentAsync(HelpdeskIncidentDispatch work, CancellationToken ct);
    Task<Result> FinishAsync(HelpdeskIncidentDispatch work, bool confirmed, CancellationToken ct);
}

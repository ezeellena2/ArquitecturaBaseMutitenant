using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Cada paso confirma su estado local antes de que el turno continúe con otra llamada.</summary>
public interface IHelpdeskOutgoingService
{
    Task<Result<HelpdeskOutgoing?>> PrepareAsync(Guid requestId, CancellationToken ct);
    Task<Result<HelpdeskOutgoing?>> ReopenedAsync(HelpdeskOutgoing sent, CancellationToken ct);
    Task<Result> FinishAsync(HelpdeskOutgoing sent, HelpdeskTicketResult result, CancellationToken ct);
}

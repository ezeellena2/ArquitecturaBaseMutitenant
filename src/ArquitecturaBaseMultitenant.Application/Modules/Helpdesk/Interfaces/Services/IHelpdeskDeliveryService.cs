using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Dos escrituras separadas por la llamada externa. El cuerpo solo sale en un alta autorizada.</summary>
public interface IHelpdeskDeliveryService
{
    Task<Result<HelpdeskDispatch?>> PrepareAsync(Guid id, CancellationToken ct);
    Task<Result> RecordAsync(HelpdeskDispatch work, HelpdeskTicketResult reply, CancellationToken ct);
}

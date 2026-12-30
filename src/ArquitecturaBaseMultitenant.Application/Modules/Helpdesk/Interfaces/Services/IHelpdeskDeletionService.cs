using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Retiro local de un pedido cerrado sin modificar el caso externo.</summary>
public interface IHelpdeskDeletionService
{
    Task<Result> DeleteAsync(Guid requestId, uint version, CancellationToken ct);
}

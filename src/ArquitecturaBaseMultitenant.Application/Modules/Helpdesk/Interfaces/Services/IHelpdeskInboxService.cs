using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Proyecta el pedido de la organización activa antes de intentar su entrega al proveedor.</summary>
public interface IHelpdeskInboxService
{
    Task<Result> PublishAsync(Guid requestId, CancellationToken ct);
}

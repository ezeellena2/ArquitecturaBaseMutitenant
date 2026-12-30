using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Consulta el hilo de un pedido sin avanzar la lectura hasta que la pantalla confirme la página.</summary>
public interface IHelpdeskMessageQueryService
{
    Task<Result<HelpdeskMessagePageResponse>> ListAsync(Guid requestId, string? after, int pageSize, CancellationToken ct);
}

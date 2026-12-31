using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Suma a la persona de la organización activa a un pedido compartido que sigue abierto.</summary>
public interface IHelpdeskJoinService
{
    Task<Result<HelpdeskMessageResponse>> JoinAsync(Guid id, HelpdeskJoinRequest request, CancellationToken ct);
}

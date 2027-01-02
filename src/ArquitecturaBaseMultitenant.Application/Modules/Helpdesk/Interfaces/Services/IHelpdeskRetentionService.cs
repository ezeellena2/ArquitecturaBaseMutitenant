using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Un lote por llamada en el ámbito activo. Devuelve desde dónde seguir o nulo si no queda nada.</summary>
public interface IHelpdeskRetentionService
{
    Task<Result<Guid?>> CleanRequestsAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct);
    Task<Result<Guid?>> CleanIncidentsAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Consulta central sin contenido de los pedidos ni datos de sus autores.</summary>
public interface IPlatformHelpdeskReader
{
    Task<PlatformHelpdeskPageResponse> ListAsync(PlatformHelpdeskQuery query, CancellationToken ct);
    Task<PlatformHelpdeskRequestResponse?> FindAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<HelpdeskDelayedDeliveryRow>> ListDelayedAsync(DateTime beforeUtc, int limit, CancellationToken ct);
}

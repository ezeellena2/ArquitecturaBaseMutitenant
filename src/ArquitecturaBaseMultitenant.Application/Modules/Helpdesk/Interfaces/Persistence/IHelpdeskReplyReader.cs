using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Solo respuestas de Soporte entregadas y sin retirar en el pedido de la organización actual.
/// Filtra antes de limitar, de más reciente a más antigua por creación e identificador.</summary>
public interface IHelpdeskReplyReader
{
    const int MaxReplies = 5;

    Task<HelpdeskThreadScopeRow?> SharedScopeAsync(Guid requestId, CancellationToken ct);

    Task<IReadOnlyList<HelpdeskMessageRow>> LatestAsync(Guid requestId, int limit, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Serializa el acuse con la actualización y el borrado del pedido bajo el bloqueo de Soporte.</summary>
public interface IHelpdeskNoticeRepository
{
    Task<HelpdeskSeenRow?> LockAsync(HelpdeskMemberAccess member, Guid requestId, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>El último hecho visible de cada episodio pendiente de la persona en su período actual.</summary>
public interface IHelpdeskNoticeReader
{
    Task<IReadOnlyList<HelpdeskNoticeRow>> ListUnseenAsync(HelpdeskMemberAccess member, int limit, CancellationToken ct);
}

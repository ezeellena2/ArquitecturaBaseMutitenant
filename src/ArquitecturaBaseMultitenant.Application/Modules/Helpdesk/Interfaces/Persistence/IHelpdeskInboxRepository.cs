using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Serializa una publicación sin escribir en la base de la organización.</summary>
public interface IHelpdeskInboxRepository
{
    Task<HelpdeskRequest?> ReadRequestAsync(Guid id, CancellationToken ct);
    Task<HelpdeskTicket?> LockAsync(Guid id, CancellationToken ct);
    void Add(HelpdeskTicket ticket);
}

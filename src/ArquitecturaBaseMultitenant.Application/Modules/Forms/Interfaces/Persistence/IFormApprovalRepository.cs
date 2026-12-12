using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Escribe y bloquea tareas dentro de la UoW que ya tomó la respuesta.</summary>
public interface IFormApprovalRepository
{
    void Add(FormApprovalTask task);
    Task<FormApprovalTask?> LockLatestAsync(Guid definitionId, Guid recordId, CancellationToken ct);
}

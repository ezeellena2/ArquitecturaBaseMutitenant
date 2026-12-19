using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormCatalogDeletionReader
{
    Task<FormCatalogDeletionRow?> FindAsync(Guid catalogId, CancellationToken ct);
}

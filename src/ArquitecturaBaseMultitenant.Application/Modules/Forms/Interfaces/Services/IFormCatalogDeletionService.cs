using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormCatalogDeletionService
{
    Task<Result<FormCatalogDeletionResponse>> GetAsync(Guid catalogId, CancellationToken ct);

    /// <summary>Revalida bajo bloqueo y elimina con auditoría únicamente si la cobertura vigente lo permite.</summary>
    Task<Result> DeleteAsync(Guid catalogId, uint version, CancellationToken ct);
}

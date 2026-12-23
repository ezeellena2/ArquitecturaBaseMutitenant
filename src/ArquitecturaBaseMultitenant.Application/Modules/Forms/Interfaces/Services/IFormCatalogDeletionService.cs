using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormCatalogDeletionService
{
    Task<Result<FormCatalogDeletionResponse>> GetAsync(Guid catalogId, CancellationToken ct);

    /// <summary>Revalida la confirmación bajo bloqueo. No elimina ni emite una autorización reutilizable.</summary>
    Task<Result> CheckConfirmationAsync(Guid catalogId, uint version, CancellationToken ct);
}

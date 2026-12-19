using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormCatalogDeletionService
{
    Task<Result<FormCatalogDeletionResponse>> GetAsync(Guid catalogId, CancellationToken ct);
}

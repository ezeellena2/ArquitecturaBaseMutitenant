using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentRetentionService
{
    Task<Result<int>> ProcessBatchAsync(DateTime nowUtc, CancellationToken ct);
}

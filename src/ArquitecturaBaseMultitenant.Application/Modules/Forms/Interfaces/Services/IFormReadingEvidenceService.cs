using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormReadingEvidenceService
{
    Task<Result<FormReadingStatsResponse>> GetStatsAsync(Guid definitionId, CancellationToken ct);
    Task<Result<PagedResult<FormReadingExampleResponse>>> ListExamplesAsync(Guid definitionId, FormReadingExamplesRequest request, CancellationToken ct);
}

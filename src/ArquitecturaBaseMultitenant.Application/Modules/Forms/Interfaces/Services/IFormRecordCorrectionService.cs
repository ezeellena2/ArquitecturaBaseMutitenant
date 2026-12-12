using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormRecordCorrectionService
{
    Task<Result<FormRecordCorrectionResponse>> GetAsync(Guid formId, Guid recordId, bool own, CancellationToken ct);
    Task<Result<PagedResult<FormEntryOptionResponse>>> ListOptionsAsync(Guid formId, Guid recordId, Guid fieldId,
        FormEntryOptionsRequest request, bool own, CancellationToken ct);
    Task<Result<IdempotentReplayResponse<FormRecordCorrectedResponse>>> CorrectAsync(Guid formId, Guid recordId,
        FormRecordCorrectionRequest request, bool own, CancellationToken ct);
}

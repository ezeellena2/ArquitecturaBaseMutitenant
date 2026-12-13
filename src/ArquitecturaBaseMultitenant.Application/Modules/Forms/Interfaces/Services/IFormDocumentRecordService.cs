using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentRecordService
{
    Task<Result<IdempotentReplayResponse<FormDocumentRecordedResponse>>> RecordAsync(Guid documentId, FormDocumentRecordRequest request,
        CancellationToken ct);
}

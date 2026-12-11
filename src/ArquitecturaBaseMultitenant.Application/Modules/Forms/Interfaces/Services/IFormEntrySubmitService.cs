using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormEntrySubmitService
{
    Task<Result<IdempotentReplayResponse<FormEntrySubmittedResponse>>> SubmitAsync(Guid formId, FormEntrySubmitRequest request,
        CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentAuthoringService
{
    Task<Result<FormDocumentBuildProposalResponse>> ProposeAsync(Guid documentId, CancellationToken ct);
    Task<Result<IdempotentReplayResponse<FormDetailResponse>>> CreateAsync(Guid documentId, CreateFormDocumentDraft request, CancellationToken ct);
}

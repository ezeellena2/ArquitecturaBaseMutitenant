using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormTemplateUseService
{
    Task<Result<FormTemplateUseProposalResponse>> GetProposalAsync(Guid templateId, CancellationToken ct);

    Task<Result<IdempotentReplayResponse<FormDetailResponse>>> UseAsync(UseFormTemplateRequest request, CancellationToken ct);
}

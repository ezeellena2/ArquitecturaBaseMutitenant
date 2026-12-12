using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormApprovalService
{
    Task<Result<FormApprovalDecisionResponse>> DecideAsync(Guid definitionId, Guid recordId, FormApprovalDecisionRequest request,
        CancellationToken ct);
}

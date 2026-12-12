using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormApprovalQueueService
{
    Task<Result<PagedResult<PendingFormApprovalsResponse>>> ListPendingAsync(FormApprovalPageRequest request, CancellationToken ct);
    Task<Result<PagedResult<FormApprovalItemResponse>>> ListAsync(Guid definitionId, FormApprovalPageRequest request, CancellationToken ct);
    Task<Result<FormApprovalDetailResponse>> GetAsync(Guid definitionId, Guid taskId, CancellationToken ct);
    Task<Result<FormApprovalContinuationResponse>> ContinueAsync(Guid definitionId, Guid taskId, FormApprovalContinuationRequest request,
        CancellationToken ct);
}

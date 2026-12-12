using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormApprovalReader
{
    Task<bool> CanSeeFormAsync(Guid definitionId, CancellationToken ct);
    Task<PagedResult<FormApprovalQueueRow>> ListAsync(Guid definitionId, FormApprovalViewer viewer, FormApprovalPageRequest request,
        CancellationToken ct);
    Task<FormApprovalQueueRow?> FindAsync(Guid definitionId, Guid taskId, FormApprovalViewer viewer, CancellationToken ct);
    Task<FormApprovalQueueContinuationRow?> ContinueAsync(Guid definitionId, Guid taskId, FormApprovalViewer viewer,
        FormApprovalContinuationRequest request, CancellationToken ct);
    Task<PagedResult<FormApprovalGroupRow>> ListPendingAsync(FormApprovalViewer viewer, FormApprovalPageRequest request, CancellationToken ct);
    Task<PagedResult<FormApprovalGroupRow>> ListHomePendingAsync(FormApprovalViewer viewer, FormApprovalPageRequest request, CancellationToken ct);
    Task<IReadOnlyList<FormApprovalGroupRow>> ListNotificationsAsync(FormApprovalViewer viewer, int limit, CancellationToken ct);
    Task<bool> HasPendingAsync(Guid definitionId, FormApprovalViewer viewer, CancellationToken ct);
    Task<string?> FindRejectionReasonAsync(Guid definitionId, Guid recordId, CancellationToken ct);
}

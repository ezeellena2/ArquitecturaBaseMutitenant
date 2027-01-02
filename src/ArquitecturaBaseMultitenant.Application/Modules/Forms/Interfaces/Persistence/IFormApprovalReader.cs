using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Lee lo que espera aprobación y quién queda afuera de decidirlo, siempre con los roles de quien mira.</summary>
public interface IFormApprovalReader
{
    /// <summary>La persona a excluir al abrir la tarea, aun si ya se liberó el archivo.</summary>
    Task<Guid?> FindReviewerAsync(Guid documentId, CancellationToken ct);
    /// <summary>El miembro que cargó la respuesta, o null si fue un cliente o se dio de baja.</summary>
    Task<Guid?> FindRespondentAsync(Guid recordId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListCorrectorsAsync(Guid definitionId, Guid revisionId, CancellationToken ct);
    Task<bool> HasCorrectedAsync(Guid definitionId, Guid revisionId, Guid userId, CancellationToken ct);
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

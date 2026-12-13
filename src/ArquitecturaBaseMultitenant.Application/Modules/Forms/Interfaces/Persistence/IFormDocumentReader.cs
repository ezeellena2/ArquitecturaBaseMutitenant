using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentReader
{
    Task<PagedResult<FormDocumentListRow>> SearchAsync(FormDocumentQuery query, CancellationToken ct);
    Task<FormDocumentFacetsResponse> CountAsync(FormDocumentQuery query, CancellationToken ct);
    Task<FormDocumentDetailRow?> FindAsync(Guid documentId, bool includeContactNames, CancellationToken ct);
    Task<FormDocumentPendingRow?> CountPendingAsync(DateTime storedExpiryAfterUtc, CancellationToken ct);
    Task<FormDocumentPendingRow?> FindSimilarAsync(int minimum, DateTime storedDeleteAfterUtc, CancellationToken ct);
    Task<Guid?> FindFileIdAsync(Guid documentId, CancellationToken ct);
    Task<PagedResult<FormDocumentSenderOptionResponse>> ListSendersAsync(FormDocumentSenderOptionsRequest request,
        bool includeContactNames, CancellationToken ct);
}

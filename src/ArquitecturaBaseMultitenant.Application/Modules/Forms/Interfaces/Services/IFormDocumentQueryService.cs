using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentQueryService
{
    Task<Result<PagedResult<FormDocumentRowResponse>>> SearchAsync(FormDocumentSearchRequest request, CancellationToken ct);
    Task<Result<FormDocumentFacetsResponse>> CountAsync(FormDocumentSearchRequest request, CancellationToken ct);
    Task<Result<FormDocumentDetailResponse>> FindAsync(Guid id, CancellationToken ct);
    Task<Result<Guid>> FindFileIdAsync(Guid id, CancellationToken ct);
    Task<Result<PagedResult<FormDocumentSenderOptionResponse>>> ListSendersAsync(FormDocumentSenderOptionsRequest request, CancellationToken ct);
}

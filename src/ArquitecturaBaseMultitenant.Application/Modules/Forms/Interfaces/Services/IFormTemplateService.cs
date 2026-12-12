using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormTemplateService
{
    Task<Result<PagedResult<FormTemplateListItemResponse>>> ListAsync(FormTemplateListRequest request, CancellationToken ct);
    Task<Result<FormTemplateFilterCountsResponse>> CountAsync(string? search, Guid? categoryId, CancellationToken ct);
    Task<Result<FormTemplateDetailResponse>> CreateAsync(FormTemplateCreate request, CancellationToken ct);
    Task<Result<FormTemplateDetailResponse>> GetAsync(Guid id, CancellationToken ct);
    Task<Result<CursorResult<FormTemplateVersionResponse>>> ListVersionsAsync(Guid id, FormTemplateVersionListRequest request, CancellationToken ct);
    Task<Result<VersionResponse>> SaveDraftAsync(Guid id, FormTemplateSaveDraft request, CancellationToken ct);
    Task<Result<FormTemplatePublicationCheckResponse>> CheckPublicationAsync(Guid id, CancellationToken ct);
    Task<Result<FormTemplatePublishResponse>> PublishAsync(Guid id, FormTemplateTransition request, CancellationToken ct);
    Task<Result<VersionResponse>> RetireAsync(Guid id, FormTemplateTransition request, CancellationToken ct);
}

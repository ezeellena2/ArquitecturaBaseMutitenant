using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormTemplateReader
{
    Task<PagedResult<FormTemplateListItemResponse>> ListAsync(FormTemplateListRequest request, CancellationToken ct);
    Task<FormTemplateFilterCountsResponse> CountAsync(string? search, Guid? categoryId, CancellationToken ct);
    Task<FormTemplateDetailResponse?> FindAsync(Guid id, CancellationToken ct);
    Task<CursorResult<FormTemplateVersionResponse>?> ListVersionsAsync(Guid id, FormTemplateVersionListRequest request, CancellationToken ct);
    Task<PagedResult<PlatformFormTemplateCategoryResponse>> ListCategoriesAsync(FormTemplateCategoryListRequest request, CancellationToken ct);
}

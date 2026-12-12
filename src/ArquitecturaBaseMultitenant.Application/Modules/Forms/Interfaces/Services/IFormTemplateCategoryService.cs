using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormTemplateCategoryService
{
    Task<Result<PagedResult<PlatformFormTemplateCategoryResponse>>> ListAsync(FormTemplateCategoryListRequest query, CancellationToken ct);
    Task<Result<PlatformFormTemplateCategoryResponse>> CreateAsync(FormTemplateCategoriesWrite request, CancellationToken ct);
    Task<Result<VersionResponse>> UpdateAsync(Guid categoryId, FormTemplateCategoriesWrite request, CancellationToken ct);
    Task<Result<VersionResponse>> MoveAsync(Guid categoryId, FormTemplateCategoryMove request, CancellationToken ct);
    Task<Result> DeleteAsync(Guid categoryId, FormTemplateTransition request, CancellationToken ct);
}

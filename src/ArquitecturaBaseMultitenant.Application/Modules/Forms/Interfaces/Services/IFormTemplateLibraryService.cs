using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormTemplateLibraryService
{
    Task<Result<PagedResult<FormLibraryItemResponse>>> ListAsync(FormLibraryListRequest request, CancellationToken ct);

    Task<Result<PagedResult<FormLibraryCategoryResponse>>> ListCategoriesAsync(FormLibraryCategoryRequest request, CancellationToken ct);

    Task<Result<FormLibraryDetailResponse>> GetAsync(Guid templateId, CancellationToken ct);
}

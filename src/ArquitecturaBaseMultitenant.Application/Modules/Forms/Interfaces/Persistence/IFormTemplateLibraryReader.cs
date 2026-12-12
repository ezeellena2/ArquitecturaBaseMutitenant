using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormTemplateLibraryReader
{
    Task<PagedResult<FormLibraryItemResponse>> ListAsync(FormLibraryListRequest request, CancellationToken ct);

    Task<PagedResult<FormLibraryCategoryResponse>> ListCategoriesAsync(FormLibraryCategoryRequest request, CancellationToken ct);

    Task<FormPublishedTemplateRow?> FindAsync(Guid templateId, CancellationToken ct);
}

public sealed record FormPublishedTemplateRow(Guid Id, int VersionNumber, string Name, string Snapshot,
    FormTemplateCategoryLabel Category, FormTemplateUseResponse? UsedIn)
{
    public override string ToString() => nameof(FormPublishedTemplateRow);
}

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record FormTemplateListHttpQuery(int? Page, int? PageSize, string? Search, string? Sort, string? State, Guid? CategoryId);
public sealed record FormTemplateFilterCountsHttpQuery(string? Search, Guid? CategoryId);
public sealed record FormTemplateVersionsHttpQuery(string? After, int? Limit);
public sealed record FormLibraryListHttpQuery(int? Page, int? PageSize, string? Search, Guid? CategoryId);
public sealed record FormLibraryCategoryHttpQuery(int? Page, int? PageSize, string? Search);

public sealed record CreateFormTemplateHttpRequest(string? Name, Guid CategoryId);
public sealed record SaveFormTemplateDraftHttpRequest(FormTemplateDraft Draft, Guid CategoryId, uint Version)
{
    public override string ToString() => nameof(SaveFormTemplateDraftHttpRequest);
}

public sealed record PublishFormTemplateHttpRequest(uint Version, string? Reason);
public sealed record RetireFormTemplateHttpRequest(uint Version, string? Reason);
public sealed record DeleteFormTemplateCategoryHttpRequest(uint Version, string? Reason);
public sealed record CreateFormTemplateCategoryHttpRequest(string? Name, string? Reason);
public sealed record UpdateFormTemplateCategoryHttpRequest(string? Name, uint Version, string? Reason);
public sealed record MoveFormTemplateCategoryHttpRequest(FormCatalogMoveDirection Direction, uint Version, string? Reason);
public sealed record UseFormTemplateHttpRequest(string? Name, string? Prefix, Guid? FolderId = null);

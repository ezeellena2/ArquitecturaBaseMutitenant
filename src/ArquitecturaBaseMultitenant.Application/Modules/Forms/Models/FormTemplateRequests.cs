using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormTemplateListRequest : PagedRequest
{
    public static readonly IReadOnlyList<string> SortableFields = ["name", "category", "state", "usedByCount", "lastPublishedAtUtc"];
    public string? State { get; init; }
    public Guid? CategoryId { get; init; }
}

public sealed record FormTemplateCategoryListRequest : PagedRequest;
public sealed record FormTemplateVersionListRequest : CursorRequest;
public sealed record FormTemplateCategoriesWrite(string? Name, string? Reason, uint? Version = null);
public sealed record FormTemplateCategoryMove(FormCatalogMoveDirection Direction, uint Version, string? Reason);
public sealed record FormTemplateTransition(uint Version, string? Reason);
public sealed record FormTemplateSaveDraft(FormTemplateDraft Draft, Guid CategoryId, uint Version)
{
    public override string ToString() => nameof(FormTemplateSaveDraft);
}
public sealed record FormTemplateCreate(string? Name, Guid CategoryId);

using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormLibraryListRequest : PagedRequest
{
    public Guid? CategoryId { get; init; }
}

public sealed record FormLibraryCategoryRequest : PagedRequest;

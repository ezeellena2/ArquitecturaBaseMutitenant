using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormEntryOptionsRequest : PagedRequest
{
    public const int Size = 50;
    public const int SummarySize = 1;

    public Guid? DependsOn { get; init; }
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record ListFormEntriesRequest : PagedRequest
{
    public const string OwnCount = "ownCount";
    public const string LastOwnNumber = "lastOwnNumber";
    public const string LastOwnAtUtc = "lastOwnAtUtc";
    public const string Active = "active";
    public const string Deactivated = "deactivated";

    public static readonly IReadOnlyCollection<string> SortableFields = ["name", OwnCount, LastOwnNumber, LastOwnAtUtc];

    public string? Status { get; init; }
    public Guid? FolderId { get; init; }
    public bool WithoutFolder { get; init; }
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

public enum ConversationAgentStatus { All, Active, Inactive }

public sealed record ConversationAgentListRequest : PagedRequest
{
    public static IReadOnlyList<string> SortFields { get; } = ["name", "isPrimary", "status"];
    public ConversationAgentStatus Status { get; init; }
}

public sealed record ConversationAgentIdentity(Guid Id, string Name, bool IsPrimary, bool IsActive);

public sealed record ConversationAgentFilterCounts(int All, int Active, int Inactive);

using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public enum ConversationTopicFilter { Pending, Unreviewed, Open, Dismissed }

public sealed record ConversationTopicListRequest : PagedRequest
{
    public string? Status { get; init; }

    internal static IReadOnlyList<string> FilterValues { get; } = Enum.GetNames<ConversationTopicFilter>();

    public ConversationTopicFilter Filter => string.IsNullOrWhiteSpace(Status) ? ConversationTopicFilter.Pending
        : Enum.Parse<ConversationTopicFilter>(Status, ignoreCase: true);

    public static IReadOnlyList<string> SortFields { get; } =
        ["topic", "description", "questions", "people", "lastAtUtc", "state", "dismissedBy", "dismissedAtUtc"];
}

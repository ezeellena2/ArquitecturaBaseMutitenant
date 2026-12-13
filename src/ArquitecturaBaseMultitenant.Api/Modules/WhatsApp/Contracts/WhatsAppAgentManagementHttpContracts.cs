using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;

public sealed record WhatsAppAgentListHttpQuery(int? Page, int? PageSize, string? Search, string? Status, string? Sort)
{
    public static readonly IReadOnlyCollection<string> SortableFields = ["name", "isPrimary", "status"];
    public static readonly IReadOnlyCollection<string> StatusValues = ["all", "active", "inactive"];

    public ConversationAgentListRequest ToRequest() => new()
    {
        Page = Page ?? PagedRequest.DefaultPage,
        PageSize = PageSize ?? PagedRequest.DefaultPageSize,
        Search = Search,
        Sort = Sort,
        Status = Status switch
        {
            null or "all" => ConversationAgentStatus.All,
            "active" => ConversationAgentStatus.Active,
            "inactive" => ConversationAgentStatus.Inactive,
            _ => (ConversationAgentStatus)(-1),
        },
    };
}

public sealed record CreateWhatsAppAgentHttpRequest(string? Name)
{
    public const int MaxNameLength = TextLimits.OrganizationName;

    public override string ToString() => nameof(CreateWhatsAppAgentHttpRequest);
}

public sealed record SetWhatsAppTeamAgentHttpRequest(Guid? AssistantId, uint? Version);

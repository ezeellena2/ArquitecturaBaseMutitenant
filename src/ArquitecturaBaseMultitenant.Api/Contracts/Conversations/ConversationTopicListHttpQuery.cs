namespace ArquitecturaBaseMultitenant.Api.Contracts.Conversations;

public sealed record ConversationTopicListHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, string? Status);

using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

public interface IConversationAgentReader
{
    Task<Result<ConversationAgentConfig>> GetAsync(CancellationToken ct);

    Task<Result<ConversationAgentConfig>> GetRuntimeAsync(CancellationToken ct) => GetAsync(ct);

    Task<Result> CheckCanTakeChatAsync(StructuredConversationInbox inbox, CancellationToken ct) =>
        Task.FromResult(Result.Failure(ConversationAgentErrors.Unavailable));

    Task<ConversationQuotaResponse?> ReadQuotaAsync(CancellationToken ct) =>
        Task.FromResult<ConversationQuotaResponse?>(null);
}

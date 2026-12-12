using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.Conversations;

internal sealed class DisabledConversationAgent : IConversationAgent, IConversationAgentSettings, IConversationAgentReader
{
    public Task<Result<ConversationProposal>> ProposeAsync(ConversationTurn turn, CancellationToken ct) =>
        UnavailableAsync<ConversationProposal>(ct);

    public Task<Result<string>> SuggestReplyAsync(ConversationTurn turn, CancellationToken ct) =>
        UnavailableAsync<string>(ct);

    public Task<Result<ConversationAgentVersions>> SaveAsync(ConversationAgentConfig config, CancellationToken ct) =>
        UnavailableAsync<ConversationAgentVersions>(ct);

    public Task<Result<ConversationAgentTestResult>> TestAsync(ConversationAgentTest test, CancellationToken ct) =>
        UnavailableAsync<ConversationAgentTestResult>(ct);

    public Task<Result<ConversationAgentConfig>> GetAsync(CancellationToken ct) =>
        UnavailableAsync<ConversationAgentConfig>(ct);

    private static Task<Result<T>> UnavailableAsync<T>(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<T>(ConversationAgentErrors.Unavailable));
    }
}

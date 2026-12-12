using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.Conversations;

internal sealed class DisabledConversationAgent : IConversationAgent, IConversationAgentSettings, IConversationAgentReader, IConversationAgentCreationService
{
    public Task<Result<ConversationProposal>> ProposeAsync(ConversationTurn turn, CancellationToken ct) =>
        UnavailableAsync<ConversationProposal>(ct);

    public Task<Result<string>> SuggestReplyAsync(ConversationTurn turn, CancellationToken ct) =>
        UnavailableAsync<string>(ct);

    public Task<Result<ConversationAgentIdentity>> CreateBoundAsync(string? name, CancellationToken ct) => CreateAsync(name, ct);

    public Task<Result<ConversationAgentIdentity>> CreateAsync(string? name, CancellationToken ct) =>
        UnavailableAsync<ConversationAgentIdentity>(ct);

    public Task<Result<VersionResponse>> SetActiveAsync(Guid id, bool active, uint version, CancellationToken ct) =>
        UnavailableAsync<VersionResponse>(ct);

    public Task<Result<ConversationAgentVersions>> SaveAsync(Guid? agentId, ConversationAgentConfig config, CancellationToken ct) =>
        UnavailableAsync<ConversationAgentVersions>(ct);

    public Task<Result<ConversationAgentTestResult>> TestAsync(Guid? agentId, ConversationAgentTest test, CancellationToken ct) =>
        UnavailableAsync<ConversationAgentTestResult>(ct);

    public Task<Result<ConversationAgentConfig>> GetAsync(Guid? agentId, CancellationToken ct) =>
        UnavailableAsync<ConversationAgentConfig>(ct);

    public Task<Result<PagedResult<ConversationAgentIdentity>>> ListAsync(ConversationAgentListRequest request, CancellationToken ct) =>
        UnavailableAsync<PagedResult<ConversationAgentIdentity>>(ct);

    public Task<Result<ConversationAgentFilterCounts>> CountAsync(string? search, CancellationToken ct) =>
        UnavailableAsync<ConversationAgentFilterCounts>(ct);

    public Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<ConversationAgentIdentity>>([]);
    }

    public Task<bool> HasMultipleActiveAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }

    public Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }

    private static Task<Result<T>> UnavailableAsync<T>(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<T>(ConversationAgentErrors.Unavailable));
    }
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

public interface IConversationAgentSettings
{
    Task<Result<ConversationAgentIdentity>> CreateAsync(string? name, CancellationToken ct);

    /// <summary>La organización siempre tiene su principal: si falta, se crea con el nombre de la organización. Si existe, no lo toca.</summary>
    Task<Result> EnsurePrimaryAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Success());
    }

    Task<Result<VersionResponse>> SetActiveAsync(Guid id, bool active, uint version, CancellationToken ct);
    Task<Result<ConversationAgentVersions>> SaveAsync(Guid? agentId, ConversationAgentConfig config, CancellationToken ct);
    Task<Result<ConversationAgentVersions>> SaveAsync(ConversationAgentConfig config, CancellationToken ct) => SaveAsync(null, config, ct);
    Task<Result<ConversationAgentTestResult>> TestAsync(Guid? agentId, ConversationAgentTest test, CancellationToken ct);
    Task<Result<ConversationAgentTestResult>> TestAsync(ConversationAgentTest test, CancellationToken ct) => TestAsync(null, test, ct);

    Task<Result<PagedResult<StructuredOfferFormOption>>> ListOfferFormOptionsAsync(ConversationAgentFormOptionsRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<PagedResult<StructuredOfferFormOption>>(ConversationAgentErrors.Unavailable));
    }
}

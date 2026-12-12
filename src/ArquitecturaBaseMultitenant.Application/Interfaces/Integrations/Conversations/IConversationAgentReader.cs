using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

public interface IConversationAgentReader
{
    Task<Result<ConversationAgentConfig>> GetAsync(Guid? agentId, CancellationToken ct);
    Task<Result<ConversationAgentConfig>> GetAsync(CancellationToken ct) => GetAsync(null, ct);

    Task<Result<ConversationAgentConfig>> GetRuntimeAsync(Guid? agentId, CancellationToken ct) => GetAsync(agentId, ct);
    Task<Result<ConversationAgentConfig>> GetRuntimeAsync(CancellationToken ct) => GetRuntimeAsync(null, ct);
    Task<Result> CheckCanTakeChatAsync(StructuredConversationInbox inbox, CancellationToken ct) =>
        Task.FromResult(Result.Failure(ConversationAgentErrors.Unavailable));

    Task<ConversationQuotaResponse?> ReadQuotaAsync(CancellationToken ct) =>
        Task.FromResult<ConversationQuotaResponse?>(null);

    Task<Result<PagedResult<ConversationAgentIdentity>>> ListAsync(ConversationAgentListRequest request, CancellationToken ct);
    Task<Result<ConversationAgentFilterCounts>> CountAsync(string? search, CancellationToken ct);
    Task<bool> HasMultipleActiveAsync(CancellationToken ct);

    /// <summary>Comprueba que el asistente propio sigue activo y lo bloquea para el efecto de la transacción abierta.</summary>
    Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct);

    /// <summary>Identidad de los agentes propios, incluso si se dieron de baja. No carga el perfil ni el conocimiento.</summary>
    Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

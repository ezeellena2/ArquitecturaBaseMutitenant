using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Formularios publicados, activos y ofrecibles del espacio actual, sin respuestas ni destinatarios.</summary>
public interface IConversationAgentFormReader
{
    Task<PagedResult<ConversationAgentFormOptionRow>> ListAsync(PagedRequest page, ConversationCaseAudience? audience, CancellationToken ct);

    Task<IReadOnlyList<ConversationAgentFormOptionRow>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

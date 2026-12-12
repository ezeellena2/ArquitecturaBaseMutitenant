using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lee la definición editable dentro del alcance de solo lectura de las propuestas.</summary>
public interface IConversationAgentActionReader
{
    Task<ConversationAgentActionRow?> ReadAsync(Guid id, CancellationToken ct);
    Task<PagedResult<ConversationAgentActionTargetRow>> ListAsync(ConversationAgentListRequest request, CancellationToken ct);
}

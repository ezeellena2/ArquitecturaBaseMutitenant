using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lee la definición editable dentro del alcance de solo lectura de las propuestas.</summary>
public interface IConversationAgentActionReader
{
    Task<ConversationAgentActionRow> ReadAsync(CancellationToken ct);
}

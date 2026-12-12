using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>Crea un asistente y enlaza la respuesta durable en la misma transacción.</summary>
public interface IConversationAgentCreationService
{
    public const string ReferenceKind = "conversation:agent-create";
    Task<Result<ConversationAgentIdentity>> CreateBoundAsync(string? name, CancellationToken ct);
}

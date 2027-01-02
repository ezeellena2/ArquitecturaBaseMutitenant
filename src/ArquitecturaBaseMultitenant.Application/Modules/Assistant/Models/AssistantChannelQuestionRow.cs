using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>De qué mensaje y chat vino un turno, para volver a autorizarlo y contestar ahí.</summary>
public sealed record AssistantChannelQuestionRow(Guid ConversationId, LinkedPersonOrigin Origin);

/// <summary>La conversación del día de un chat, si se puede seguir, y el turno de ese mensaje si ya se había admitido.</summary>
public sealed record AssistantChannelConversationRow(Guid? ConversationId, uint Version, Guid? AdmittedTurnId, Guid? AdmittedConversationId);

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Pedido para enviar un mensaje del usuario en una conversación del Asistente, con contexto de pantalla optativo.</summary>
public sealed record SendAssistantMessageRequest(string? Text, IReadOnlyList<Guid>? AttachmentIds, uint? ConversationVersion)
{
    public AssistantMessageChoiceInput? Choice { get; init; }
    public Guid? AudioRequestId { get; init; }
    public AssistantAuthoringKind? AuthoringKind { get; init; }
    public AssistantMessageContextInput? Context { get; init; }

    public override string ToString() => "SendAssistantMessageRequest { [REDACTED] }";
}

/// <summary>Elección de una opción ofrecida por el servidor en un mensaje concreto de la conversación.</summary>
public sealed record AssistantMessageChoiceInput(Guid MessageId, Guid ChoiceId);

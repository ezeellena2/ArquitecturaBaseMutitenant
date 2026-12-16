using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>Contexto que entrega el canal después de aplicar su ventana y cortar el historial a diez mensajes.</summary>
public sealed record ConversationTurn(
    Guid TurnId,
    Guid ChannelId,
    Guid ChannelConversationId,
    StructuredRecipient Recipient,
    StructuredConversationInbox Inbox,
    IReadOnlyList<ConversationTurnMessage> Messages,
    IReadOnlyList<StructuredFormOfferCandidate> Candidates,
    IReadOnlyList<ConversationPriorAction> PriorActions,
    IReadOnlyList<ConversationAllowedAction> AllowedActions)
{
    /// <summary>Temas revisados de la organización que todavía no tienen una respuesta confirmada.</summary>
    public IReadOnlyList<string> ReviewedTopics { get; init; } = [];
    /// <summary>Contexto W3C de la entrada que abrió la ráfaga, aportado por el canal.</summary>
    public string? TraceParent { get; init; }

    /// <summary>Asistente que resolvió el canal. Si falta, el módulo Assistant usa el principal.</summary>
    public Guid? AgentId { get; init; }

    /// <summary>El canal habilita la recuperación únicamente al volver a procesar esta ráfaga durable.</summary>
    internal DateTime? BurstDueAtUtc { get; init; }

    public override string ToString() => nameof(ConversationTurn);
}

public sealed record ConversationTurnMessage(Guid Id, DateTime AtUtc, bool IsIncoming, ConversationInputKind Kind, string Text)
{
    public override string ToString() => nameof(ConversationTurnMessage);
}

public sealed record ConversationPriorAction(ConversationActionKind Kind, Guid? CaseId, Guid? DefinitionId, DateTime AtUtc);

public sealed record ConversationAllowedAction(ConversationActionKind Kind, string Description)
{
    public override string ToString() => nameof(ConversationAllowedAction);
}

/// <summary>Las acciones y temas precisan validación y ejecución por el canal.</summary>
public sealed record ConversationProposal(IReadOnlyList<ConversationProposedAction> Actions, StructuredMissingForm? MissingForm = null)
{
    public StructuredMissingForm? UnansweredTopic { get; init; }

    public override string ToString() => nameof(ConversationProposal);
}

public sealed record ConversationProposedAction(Guid? CaseId, ConversationActionKind Kind, Guid? DefinitionId,
    string? Reply, string? Why, IReadOnlyList<ConversationAgentUsedField> Used, IReadOnlyList<StructuredCapturedValue> Prefill)
{
    public override string ToString() => nameof(ConversationProposedAction);
}

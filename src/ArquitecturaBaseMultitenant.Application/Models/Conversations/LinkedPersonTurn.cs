namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>Referencias internas del mensaje y del permiso que tenía la persona al preguntar. No acreditan identidad.</summary>
public sealed record LinkedPersonOrigin(Guid ChatId, Guid MessageId, Guid PeriodId, Guid PhoneId, DateTime AllowedAtUtc);

/// <summary>Solo lleva la pregunta y su origen. El actor y la clave se toman del alcance de ejecución.</summary>
public sealed record LinkedPersonQuestion(LinkedPersonOrigin Origin, string Text)
{
    /// <summary>Una opción que ofreció la respuesta anterior. El Asistente vuelve a comprobarla y no depende del texto.</summary>
    public LinkedPersonSelection? Selection { get; init; }

    public override string ToString() => nameof(LinkedPersonQuestion);
}

/// <summary>Recibo del servidor que la entrega debe contrastar con el turno original.</summary>
public sealed record LinkedPersonTurn(Guid TenantId, Guid AccountId, LinkedPersonOrigin Origin, Guid RequestId,
    Guid ConversationId, Guid TurnId);

/// <summary>El canal solo recibe texto cuando el turno terminó y se pudieron revalidar sus lecturas.</summary>
public sealed record LinkedPersonAnswer(LinkedPersonAnswerState State, string? Text)
{
    /// <summary>Lo que se puede elegir para seguir, con los nombres que esa persona puede ver ahora.</summary>
    public IReadOnlyList<LinkedPersonChoice> Choices { get; init; } = [];

    /// <summary>Lo que preparó para confirmar, si el pedido era un cambio.</summary>
    public LinkedPersonProposal? Proposal { get; init; }

    /// <summary>El mensaje del Asistente que ofreció las opciones.</summary>
    public Guid MessageId { get; init; }

    public override string ToString() => nameof(LinkedPersonAnswer);
}

/// <summary>
/// <c>Revoked</c>: se consultó algo que esa persona ya no puede ver. No dice qué. <c>Changed</c>: conserva el permiso, pero la misma consulta ya no
/// trae lo mismo.
/// </summary>
public enum LinkedPersonAnswerState { Pending, Complete, Stopped, Expired, Failed, Revoked, Changed }

public sealed record LinkedPersonChoice(Guid Id, string Label)
{
    public override string ToString() => nameof(LinkedPersonChoice);
}

public sealed record LinkedPersonSelection(Guid MessageId, Guid ChoiceId);

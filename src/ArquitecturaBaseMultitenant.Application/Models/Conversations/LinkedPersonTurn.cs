namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>Referencias internas del mensaje y del permiso que tenía la persona al preguntar. No acreditan identidad.</summary>
public sealed record LinkedPersonOrigin(Guid ChatId, Guid MessageId, Guid PeriodId, Guid PhoneId, DateTime AllowedAtUtc);

/// <summary>Solo lleva la pregunta y su origen. El actor y la clave se toman del alcance de ejecución.</summary>
public sealed record LinkedPersonQuestion(LinkedPersonOrigin Origin, string Text)
{
    public override string ToString() => nameof(LinkedPersonQuestion);
}

/// <summary>Recibo del servidor que la entrega debe contrastar con el turno original.</summary>
public sealed record LinkedPersonTurn(Guid TenantId, Guid AccountId, LinkedPersonOrigin Origin, Guid RequestId,
    Guid ConversationId, Guid TurnId);

/// <summary>El canal solo recibe texto cuando el turno terminó y se pudieron revalidar sus lecturas.</summary>
public sealed record LinkedPersonAnswer(LinkedPersonAnswerState State, string? Text)
{
    public override string ToString() => nameof(LinkedPersonAnswer);
}

public enum LinkedPersonAnswerState { Pending, Complete, Stopped, Expired, Failed }

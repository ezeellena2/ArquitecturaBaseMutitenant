using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Las filas que deja el Asistente de un empleado en el chat. Ninguna guarda la pregunta ni la respuesta.</summary>
public static class WhatsAppPersonActionKind
{
    public const string Question = "PersonQuestion";
    public const string Answer = "PersonAnswer";
    public const string Consent = "PersonConsentNotice";
    public const string Terms = "PersonTermsNotice";
    public const string Attended = "PersonAttendedNotice";
    /// <summary>El botón que tocó: lo sella la entrada y lo atiende la cola. No se manda.</summary>
    public const string Confirm = "PersonConfirm";
    /// <summary>Lo que se le contestó a un botón, o que un «sí» escrito no confirma.</summary>
    public const string Result = "PersonResult";

    /// <summary>Todas: son del Asistente de la persona, no decisiones del bot que atiende el chat.</summary>
    public static readonly string[] All = [Question, Answer, Consent, Terms, Attended, Confirm, Result];
}

/// <summary>Para quién y por qué versión del aviso o de los términos salió un enlace. Si cambia cualquiera, corresponde otro.</summary>
public sealed record WhatsAppPersonNotice(Guid? PeriodId, string Version);

/// <summary>
/// Referencias de una pregunta o de su respuesta. <c>Messages</c> son todos los mensajes de la ráfaga que se contestan juntos.
/// <c>LeavesPending</c>: entre ellos había algo más que una consulta, así que el chat sigue esperando. <c>NeedsPerson</c>: pidió hablar con
/// una persona y el chat lo atiende el asistente, así que pasa a una persona después de la respuesta. <c>Outcome</c> dice qué se mandó;
/// solo <c>Answer</c> lleva datos.
/// </summary>
public sealed record WhatsAppPersonDetails(WhatsAppAssistantGrant Grant, Guid MessageId)
{
    public LinkedPersonSelection? Selection { get; init; }
    public IReadOnlyList<Guid> Messages { get; init; } = [];
    public bool LeavesPending { get; init; }
    public bool NeedsPerson { get; init; }
    public Guid? ConversationId { get; init; }
    public Guid? TurnId { get; init; }
    public WhatsAppPersonOutcome? Outcome { get; init; }

    /// <summary>La propuesta que confirma el botón de este mensaje, o la del botón que se tocó.</summary>
    public Guid? ProposalId { get; init; }

    /// <summary>Solo del botón tocado: cuál fue y a qué hora, según WhatsApp.</summary>
    public int? Button { get; init; }
    public DateTime? TappedAtUtc { get; init; }

    internal LinkedPersonTurn? Receipt() => ConversationId is { } conversation && TurnId is { } turn
        ? new(Grant.TenantId, Grant.UserId, new(Grant.ChatId, MessageId, Grant.PeriodId, Grant.PhoneId, Grant.AllowedAtUtc), MessageId, conversation, turn)
        : null;

    public override string ToString() => nameof(WhatsAppPersonDetails);
}

/// <summary>
/// <c>InApp</c>: el número también está en un celular, así que solo va el enlace. <c>Changed</c>: conserva el permiso, pero lo que se consultó
/// ya es otra cosa. Desde <c>Saved</c>, lo que se le contesta a un botón. Se guardan por su número: los nuevos van al final.
/// </summary>
public enum WhatsAppPersonOutcome
{
    Answer, InApp, Revoked, Failed, DailyLimit, MonthlyLimit, Changed,
    Saved, AlreadyDone, OnScreen, Replaced, Expired, ActionChanged, Forbidden, Off, Rejected, Unconfirmed,
    /// <summary>La cola se atrasó: no guardó y vuelve a ofrecer el botón.</summary>
    Late,
    /// <summary>«Cambiar algo»: lo próximo que escriba va a su Asistente.</summary>
    Change,
    /// <summary>Escribió «sí»: tiene que tocar el botón.</summary>
    Remind,
    NotAllowed, Taken,
}

/// <summary>Lo que hay que contestarle a un botón. Lo que no lleva <c>Title</c> ni <c>Message</c> no dice nada de la organización.</summary>
internal sealed record WhatsAppPersonActionAnswer(WhatsAppPersonOutcome Outcome, string? Title = null, string? Message = null, string? Path = null)
{
    public override string ToString() => nameof(WhatsAppPersonActionAnswer);
}

/// <summary>Lo que va al teléfono y lo que queda en el chat. Con <c>Chat</c> en null, el chat solo dice que se contestó en privado.</summary>
internal sealed record WhatsAppPersonText(string Phone, string? Chat = null)
{
    public IReadOnlyList<LinkedPersonChoice> Choices { get; init; } = [];

    /// <summary>Los botones de una propuesta: el que confirma va primero.</summary>
    public IReadOnlyList<string> Buttons { get; init; } = [];
    public override string ToString() => nameof(WhatsAppPersonText);
}

/// <summary>Lo que se sabe de quien escribió en Internos, releído con su cuenta. Sin permiso todavía, <c>Grant</c> es null.</summary>
internal sealed record WhatsAppPersonAccess(bool Offered, WhatsAppAssistantGrant? Grant, bool Attended)
{
    /// <summary>Le faltan aceptar términos: hasta que no los acepte no puede usar su Asistente, aunque ya lo haya permitido.</summary>
    public bool PendingTerms { get; init; }

    /// <summary>Sin permiso, el aviso que le corresponde ahora.</summary>
    public WhatsAppPersonNotice? Notice { get; init; }
}

/// <summary>Un mensaje recibido. <c>Text</c> es lo escrito o la transcripción; sin ninguno de los dos es null, como en una foto.</summary>
public sealed record WhatsAppInboundRow(Guid Id, DateTime AtUtc, bool Audio, string? Text)
{
    public override string ToString() => nameof(WhatsAppInboundRow);
}

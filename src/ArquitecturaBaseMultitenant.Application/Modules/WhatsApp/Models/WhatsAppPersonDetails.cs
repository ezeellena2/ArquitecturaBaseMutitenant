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

    /// <summary>Todas: son del Asistente de la persona, no decisiones del bot que atiende el chat.</summary>
    public static readonly string[] All = [Question, Answer, Consent, Terms, Attended];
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

    internal LinkedPersonTurn? Receipt() => ConversationId is { } conversation && TurnId is { } turn
        ? new(Grant.TenantId, Grant.UserId, new(Grant.ChatId, MessageId, Grant.PeriodId, Grant.PhoneId, Grant.AllowedAtUtc), MessageId, conversation, turn)
        : null;

    public override string ToString() => nameof(WhatsAppPersonDetails);
}

/// <summary>
/// <c>InApp</c>: el número también está en un celular, así que solo va el enlace. <c>Changed</c>: conserva el permiso, pero lo que se consultó
/// ya es otra cosa.
/// </summary>
public enum WhatsAppPersonOutcome { Answer, InApp, Revoked, Failed, DailyLimit, MonthlyLimit, Changed }

/// <summary>Lo que va al teléfono y lo que queda en el chat. Con <c>Chat</c> en null, el chat solo dice que se contestó en privado.</summary>
internal sealed record WhatsAppPersonText(string Phone, string? Chat = null)
{
    public IReadOnlyList<LinkedPersonChoice> Choices { get; init; } = [];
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

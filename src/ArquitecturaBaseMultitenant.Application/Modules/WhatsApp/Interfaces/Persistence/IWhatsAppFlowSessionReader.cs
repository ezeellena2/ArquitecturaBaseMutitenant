using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Consultas sin seguimiento de las sesiones de formularios enviados desde una conversación (E15, B7).</summary>
public interface IWhatsAppFlowSessionReader
{
    /// <summary>De qué conversación y bandeja salió la sesión, quién la mandó y cuándo; <c>null</c> si no es de la organización.</summary>
    Task<WhatsAppFlowSessionOriginRow?> FindOriginAsync(Guid sessionId, CancellationToken ct);
}

/// <summary>
/// El origen de una sesión de formulario (E15, B7): la conversación y su bandeja, y la cuenta que la mandó (<c>null</c> si se borró) con
/// el momento del envío.
/// </summary>
public sealed record WhatsAppFlowSessionOriginRow(Guid ConversationId, WhatsAppInbox Inbox, Guid? SentByUserId, DateTime SentAtUtc)
{
    public override string ToString() => nameof(WhatsAppFlowSessionOriginRow);
}

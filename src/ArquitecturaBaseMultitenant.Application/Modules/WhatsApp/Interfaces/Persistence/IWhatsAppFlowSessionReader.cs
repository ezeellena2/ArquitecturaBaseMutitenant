using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Consultas sin seguimiento de las sesiones de formularios enviados desde una conversación (E15, B7).</summary>
public interface IWhatsAppFlowSessionReader
{
    /// <summary>De qué conversación y bandeja salió la sesión, quién la mandó y cuándo; <c>null</c> si no es de la organización.</summary>
    Task<WhatsAppFlowSessionOriginRow?> FindOriginAsync(Guid sessionId, CancellationToken ct);

    /// <summary>La sesión de la salida, acotada a su organización, número y destinatario. Omitir referencia el pedido original.</summary>
    Task<Guid?> FindDispatchSessionIdAsync(Guid outboxMessageId, Guid channelId, string waId, WhatsAppChatMessageKind kind,
        Guid? skipSessionId, CancellationToken ct);

    /// <summary>Prellenado sellado de los envíos de documentos visibles en la página del chat.</summary>
    Task<IReadOnlyList<WhatsAppSentDocumentPrefillRow>> ListDocumentPrefillsAsync(
        Guid chatId, WhatsAppInbox inbox, IReadOnlyCollection<Guid> messageIds, DateTime cutoffUtc, CancellationToken ct);

    Task<bool> HasDeliveredDocumentOfferAsync(Guid chatId, Guid documentId, CancellationToken ct) => Task.FromResult(false);

    /// <summary>
    /// De esos vínculos, los que otro envío abierto sigue reteniendo sin contar esa respuesta, que se cierra en esta misma transacción y
    /// todavía no se escribió.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListHeldWithoutReplyAsync(IReadOnlyCollection<Guid> bindingIds, Guid closingMessageId, DateTime nowUtc,
        CancellationToken ct);

    /// <summary>
    /// Por cada vínculo pedido que todavía tiene trabajo abierto, el último vencimiento de esas sesiones y cuántas son (E17, B9 y B12):
    /// una sesión sin capturar vigente, o vencida pero con su respuesta recibida a tiempo y todavía sin capturar (tomada o esperando en
    /// la cola de entrada). Un vínculo sin trabajo abierto no aparece.
    /// </summary>
    Task<IReadOnlyList<WhatsAppFlowOpenSessionsRow>> ListOpenSessionsAsync(IReadOnlyCollection<Guid> bindingIds, DateTime nowUtc,
        CancellationToken ct);
}

public sealed record WhatsAppSentDocumentPrefillRow(Guid MessageId, string? ProtectedPrefill, bool OriginalAttached)
{
    public override string ToString() => nameof(WhatsAppSentDocumentPrefillRow);
}

/// <summary>Un vínculo con sesiones abiertas, el último vencimiento entre ellas (E17, B9) y cuántas son (B12).</summary>
public sealed record WhatsAppFlowOpenSessionsRow(Guid BindingId, DateTime LastExpiresAtUtc, int OpenSends);

/// <summary>
/// El origen de una sesión de formulario (E15, B7): la conversación y su bandeja, y la cuenta que la mandó (<c>null</c> si se borró) con
/// el momento del envío.
/// </summary>
public sealed record WhatsAppFlowSessionOriginRow(Guid ConversationId, WhatsAppInbox Inbox, Guid? SentByUserId, DateTime SentAtUtc)
{
    public bool SentByAssistant { get; init; }
    public Guid? SentByAgentId { get; init; }
    public string? ProtectedPrefill { get; init; }
    public WhatsAppFlowLocationState? LocationState { get; init; }
    public DateTime? LocationResolvedAtUtc { get; init; }
    public override string ToString() => nameof(WhatsAppFlowSessionOriginRow);
}

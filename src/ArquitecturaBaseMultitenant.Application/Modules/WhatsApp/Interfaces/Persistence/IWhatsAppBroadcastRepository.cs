using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Las difusiones de la organización del claim y sus destinatarios. Exige la transacción del caso de uso.</summary>
public interface IWhatsAppBroadcastRepository
{
    /// <summary>
    /// Serializa entre copias de la Api el conteo del tope de 24 h y el envío de las difusiones de la organización: el tope se
    /// cuenta sobre todos sus números, así que el lock es de la organización y no del número (KAN-675). Mientras pueda correr
    /// la versión anterior, que cuenta bajo el lock del número que envía, toma también ese, siempre después del de la organización.
    /// </summary>
    Task LockDailyLimitAsync(Guid channelId, CancellationToken ct);
    /// <summary>La difusión con el lock de su fila (la cancelación y el envío no se cruzan); con versión, la exige.</summary>
    Task<WhatsAppBroadcast?> GetForUpdateAsync(Guid id, uint? expectedVersion, CancellationToken ct);
    /// <summary>Los primeros destinatarios que todavía no salieron.</summary>
    Task<IReadOnlyList<WhatsAppBroadcastRecipient>> ListPendingAsync(Guid broadcastId, int limit, CancellationToken ct);
    Task<bool> HasQueuedAsync(Guid broadcastId, CancellationToken ct);
    /// <summary>
    /// Los primeros destinatarios cuyo mensaje sigue en la cola sin reservar, después de <paramref name="afterRecipientId"/>: los
    /// que una difusión en pausa o cancelada le saca. Quien los saca de verdad es la cola, bajo su lock; lo que saca no se ve
    /// hasta el commit, así que una segunda tanda en la misma transacción sigue desde el último destinatario de la anterior.
    /// Con <paramref name="onlyHeldByNumber"/>, solo los que la cola retuvo porque su número no es el que manda ahora.
    /// </summary>
    Task<IReadOnlyList<WhatsAppBroadcastRecipient>> ListQueuedAsync(Guid broadcastId, Guid? afterRecipientId, int limit, CancellationToken ct,
        bool onlyHeldByNumber = false);
    /// <summary>El último destinatario de ese contacto al que le salió una difusión (o que ya respondió) desde esa fecha.</summary>
    Task<WhatsAppBroadcastRecipient?> FindLatestSentAsync(Guid customerId, DateTime sinceUtc, CancellationToken ct);
    /// <summary>
    /// El destinatario asociado a un mensaje del outbox, con su fila bloqueada (<c>FOR UPDATE</c>) hasta el commit, para anotar
    /// la entrega, la lectura o el fallo que informa Meta. Una respuesta o una baja que se confirma antes se lee confirmada, y
    /// una que llega después espera a esta: la entrega nunca guarda encima de ellas.
    /// </summary>
    Task<WhatsAppBroadcastRecipient?> GetByOutboxMessageForUpdateAsync(Guid outboxMessageId, CancellationToken ct);
    /// <summary>Los destinatarios asociados a esos mensajes del outbox, bloqueados (<c>FOR UPDATE</c>) en orden de identificador para consolidar sin pisar respuestas ni bajas.</summary>
    Task<IReadOnlyList<WhatsAppBroadcastRecipient>> ListByOutboxMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct);
    void Add(WhatsAppBroadcast broadcast);
    void AddRecipients(IEnumerable<WhatsAppBroadcastRecipient> recipients);
}

using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// La cola de entrada de WhatsApp: lo que mandó Meta se guarda antes de contestarle y se procesa después. Acá están su reserva entre
/// copias, sus reintentos y su limpieza.
/// </summary>
public interface IWhatsAppMessageRepository
{
    Task LockStreamAsync(string phoneNumberId, string wamid, CancellationToken ct);
    Task LockEventAsync(string phoneNumberId, string wamid, string eventType, CancellationToken ct);
    Task<WhatsAppMessage?> GetEventAsync(string phoneNumberId, string wamid, string eventType, CancellationToken ct);
    /// <summary>
    /// Si esa respuesta venció sin llegar a Meta después de una pausa técnica, la suya o la de la entrada que contestaba. Un rechazo, un
    /// acuse incierto o un vencimiento común no cuentan.
    /// </summary>
    Task<bool> ExpiredAfterPauseAsync(Guid outboxMessageId, string? inboundWamid, CancellationToken ct);
    Task<Guid?> GetOutboxUserIdAsync(Guid outboxMessageId, CancellationToken ct);
    Task<Guid?> FindServiceNoticeAsync(string phoneNumberId, string quotedWamid, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppMessage>> ListDeliveryEventsAsync(string phoneNumberId, string wamid, CancellationToken ct);
    Task<WhatsAppInboundClaim?> ClaimNextAsync(DateTime nowUtc, TimeSpan leaseLifetime, int maxAttempts, CancellationToken ct);
    /// <summary>Primera entrada vencida o fin de su reserva. Ignora las que esperan un evento anterior del contacto.</summary>
    Task<DateTime?> FindInboundWakeupAsync(DateTime nowUtc, CancellationToken ct);
    Task<WhatsAppInboundHint?> GetProcessingHintAsync(Guid messageId, CancellationToken ct);
    Task<DateTime?> FindNextPostponedAsync(Guid organizationId, DateTime afterUtc, DateTime untilUtc, CancellationToken ct);
    /// <summary>Si la organización ya tiene una entrada que espera exactamente a esa hora.</summary>
    Task<bool> HasPostponedToAsync(Guid organizationId, DateTime resumeAtUtc, CancellationToken ct);
    /// <summary>Si alguna entrada, de cualquier número, espera una hora que todavía no llegó.</summary>
    Task<bool> HasPostponedInboundAsync(DateTime nowUtc, CancellationToken ct);
    /// <summary>
    /// Pasa a <paramref name="resumeAtUtc"/> hasta <paramref name="limit"/> entradas de la organización que ya se podían reclamar, sin
    /// tocar sus intentos. Saltea <paramref name="claimedId"/>, que tiene tomada quien llama, y lo que tenga tomado otra copia.
    /// </summary>
    Task PostponeReadyAsync(Guid organizationId, Guid claimedId, DateTime nowUtc, DateTime resumeAtUtc, int limit,
        bool technicalPause, CancellationToken ct);
    Task<WhatsAppMessage?> GetForUpdateAsync(Guid messageId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppMessage>> ListPendingAsync(DateTime nowUtc, int limit, CancellationToken ct);
    /// <summary>
    /// Hasta <paramref name="limit"/> filas terminadas (sin próximo intento ni lease: procesadas o aceptadas fuera de la
    /// cola) con llegada anterior o igual a <paramref name="receivedBeforeOrAtUtc"/>, las más viejas primero, sin las de
    /// <paramref name="excludedIds"/>. Lo que la cola todavía tiene que procesar no se borra.
    /// </summary>
    Task<IReadOnlyList<WhatsAppExpiredMessage>> ListExpiredAsync(DateTime receivedBeforeOrAtUtc, int limit, IReadOnlyCollection<Guid> excludedIds,
        CancellationToken ct);
    /// <summary>Al terminar la pasada, indica si quedaron entradas vencidas protegidas, sin traer su contenido.</summary>
    Task<bool> HasProtectedExpiredAsync(DateTime beforeUtc, CancellationToken ct);
    /// <summary>Reclama bajo lock (<c>FOR UPDATE SKIP LOCKED</c>) las filas de <paramref name="ids"/> que siguen vencidas y terminadas.</summary>
    Task<IReadOnlyList<WhatsAppExpiredMessage>> LockExpiredByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime receivedBeforeOrAtUtc, CancellationToken ct);
    /// <summary>Vacía en lote el contenido ya procesado, sin reservas, reintentos ni consolidación pendiente.</summary>
    Task<int> ClearExpiredTextAsync(DateTime beforeUtc, int limit, CancellationToken ct);
    /// <summary>Borra físicamente las filas bloqueadas del lote y devuelve cuántas eliminó.</summary>
    Task<int> DeleteByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    /// <summary>Las filas de aceptación y estado de entrega (<c>accepted</c> / <c>delivery_*</c>) de estos outbox.</summary>
    Task<IReadOnlyList<WhatsAppMessage>> ListDeliverySnapshotsByOutboxAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct);
    /// <summary>Si ya existe un evento encolado de ese tipo para ese envío de outbox.</summary>
    Task<bool> ExistsDeliveryEventAsync(Guid outboxMessageId, string eventType, CancellationToken ct);
    /// <summary>Filas entrantes o aceptadas cuyo usuario origen sigue siendo esa cuenta (C6b de E9).</summary>
    Task<IReadOnlyList<WhatsAppMessage>> ListOriginalForUpdateAsync(Guid userId, Guid? methodId, CancellationToken ct);
    void Add(WhatsAppMessage message);
}

/// <summary>Una entrada que cumplió su plazo, sin su contenido: alcanza para pasarle el resultado a su envío y borrarla.</summary>
public sealed record WhatsAppExpiredMessage(
    Guid Id,
    Guid? OutboxMessageId,
    Guid? ChannelId,
    string PhoneNumberId,
    string EventType,
    WhatsAppMessageStatus Status,
    string Wamid,
    string? FailureReason,
    DateTime OccurredAtUtc);

using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppMessageRepository
{
    Task LockStreamAsync(string phoneNumberId, string wamid, CancellationToken ct);
    Task LockEventAsync(string phoneNumberId, string wamid, string eventType, CancellationToken ct);
    Task<WhatsAppMessage?> GetEventAsync(string phoneNumberId, string wamid, string eventType, CancellationToken ct);
    Task<Guid?> GetOutboxUserIdAsync(Guid outboxMessageId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppMessage>> ListDeliveryEventsAsync(string phoneNumberId, string wamid, CancellationToken ct);
    Task<WhatsAppInboundClaim?> ClaimNextAsync(DateTime nowUtc, TimeSpan leaseLifetime, int maxAttempts, CancellationToken ct);
    /// <summary>Sonda de solo lectura para el rescate por minuto: si existe alguna fila de la cola de entrada lista para reclamarse.</summary>
    Task<bool> HasClaimableInboundAsync(DateTime nowUtc, CancellationToken ct);
    Task<WhatsAppInboundHint?> GetProcessingHintAsync(Guid messageId, CancellationToken ct);
    Task<DateTime?> FindNextPostponedAsync(Guid organizationId, DateTime afterUtc, DateTime untilUtc, CancellationToken ct);
    Task<WhatsAppMessage?> GetForUpdateAsync(Guid messageId, CancellationToken ct);
    Task<IReadOnlyList<WhatsAppMessage>> ListPendingAsync(DateTime nowUtc, int limit, CancellationToken ct);
    /// <summary>
    /// Hasta <paramref name="limit"/> filas terminadas (sin próximo intento ni lease: procesadas, con falla definitiva o fuera de la
    /// cola) con llegada anterior o igual a <paramref name="receivedBeforeOrAtUtc"/>, las más viejas primero, sin las de
    /// <paramref name="excludedIds"/>. Lo que la cola todavía tiene que procesar no se borra.
    /// </summary>
    Task<IReadOnlyList<WhatsAppExpiredMessage>> ListExpiredAsync(DateTime receivedBeforeOrAtUtc, int limit, IReadOnlyCollection<Guid> excludedIds,
        CancellationToken ct);
    /// <summary>Reclama bajo lock (<c>FOR UPDATE SKIP LOCKED</c>) las filas de <paramref name="ids"/> que siguen vencidas y terminadas.</summary>
    Task<IReadOnlyList<WhatsAppExpiredMessage>> LockExpiredByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime receivedBeforeOrAtUtc, CancellationToken ct);
    /// <summary>
    /// Un lote, bajo lock (<c>FOR UPDATE SKIP LOCKED</c>), de las filas con texto o nombre de perfil que llegaron antes de
    /// <paramref name="beforeUtc"/>: las de la cola que siguen pendientes conservan la fila y pierden el contenido a los 90 días.
    /// </summary>
    Task<IReadOnlyList<WhatsAppMessage>> ListExpiredTextAsync(DateTime beforeUtc, int limit, CancellationToken ct);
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

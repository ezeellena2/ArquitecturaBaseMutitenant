using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// Las difusiones de la organización del claim con sus resultados. El estado de cada destinatario que salió se lee del
/// envío (outbox y la fila «accepted» de Meta): enviado, entregado, leído o fallido; respondió y se dio de baja, de la fila.
/// La pausa trae lo guardado (motivo, número y desde cuándo): si se puede reanudar lo decide el servicio con la regla de envío.
/// </summary>
public interface IWhatsAppBroadcastReader
{
    Task<PagedResult<WhatsAppBroadcastResponse>> ListAsync(WhatsAppBroadcastListRequest request, CancellationToken ct);
    Task<WhatsAppBroadcastListResponse> ListWithCountsAsync(WhatsAppBroadcastListRequest request, CancellationToken ct);
    Task<WhatsAppBroadcastResponse?> FindAsync(Guid id, CancellationToken ct);
    Task<PagedResult<WhatsAppRecipientResponse>> ListRecipientsAsync(Guid broadcastId, WhatsAppBroadcastDetailRequest request, CancellationToken ct);
    /// <summary>Las difusiones que le salieron a un contacto, la más nueva primero.</summary>
    Task<PagedResult<WhatsAppContactBroadcastResponse>> ListForContactAsync(Guid contactId, WhatsAppContactBroadcastListRequest request, CancellationToken ct);
    /// <summary>La primera revisión vencida con salidas sin reserva que aún requieren retiro o conciliación.</summary>
    Task<Guid?> FindExpiredQueuedAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct);
    /// <summary>Si la difusión está en pausa o cancelada: lo que dejó en la cola no sale (la cola lo mira al mandarlo).</summary>
    Task<bool> IsStoppedAsync(Guid id, CancellationToken ct);
    /// <summary>
    /// La difusión que más tiempo lleva esperando para salir, salvo las de <paramref name="skipped"/>, o null. Antes, las que ya
    /// terminaron su plazo con gente pendiente: solo falta cerrarlas y no esperan lugar en el cupo.
    /// </summary>
    Task<WhatsAppDueBroadcast?> FindNextDueAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct,
        Guid? broadcastId = null);
    /// <summary>Una difusión con algún mensaje que sigue en la cola sin reservar, o null.</summary>
    Task<Guid?> FindNextQueuedAsync(IReadOnlyCollection<Guid> skipped, CancellationToken ct);
    /// <summary>
    /// Las difusiones con algún mensaje que sigue en la cola sin reservar, por id, con lo que decide si hay que sacarlo. Con
    /// <paramref name="onlyStopped"/>, solo las pausadas o canceladas y las que tienen algo retenido por su número.
    /// </summary>
    Task<IReadOnlyList<WhatsAppQueuedBroadcastRow>> ListQueuedAsync(CancellationToken ct, bool onlyStopped = false);
    /// <summary>Los números vigentes de la organización, del primero que se conectó al último, para elegir por cuál sale una difusión.</summary>
    Task<IReadOnlyList<WhatsAppBroadcastChannelRow>> ListSendingChannelsAsync(CancellationToken ct);
    /// <summary>A cuántos contactos distintos les salió una difusión desde esa fecha (el tope de Meta es por 24 horas).</summary>
    Task<int> CountContactsSentSinceAsync(DateTime sinceUtc, CancellationToken ct);
    /// <summary>
    /// Con el cupo lleno, cuándo tomó su lugar el contacto que lo tiene que soltar para que entre otro: el más viejo de los que se cuentan
    /// desde esa fecha, o el que sigue a los <paramref name="excess"/> que ya están de más. Null si soltarlos a todos no alcanza.
    /// </summary>
    Task<DateTime?> FindPlaceReleaseAsync(DateTime sinceUtc, int excess, CancellationToken ct);
    /// <summary>Las que todavía pueden mandar o tienen que cerrar, con su inicio y su plazo según la vigencia de hoy.</summary>
    Task<IReadOnlyList<WhatsAppOpenBroadcastRow>> ListOpenAsync(CancellationToken ct);
    /// <summary>Tope de coexistencia del número y último segundo con difusiones pendientes en la cola para continuarlo.</summary>
    Task<WhatsAppBroadcastQueueRow> FindQueueWindowAsync(Guid channelId, DateTime fromSecondUtc, CancellationToken ct);
}

/// <summary>Una difusión a la que le toca. Con <paramref name="WindowEnded"/>, su plazo (con la vigencia de hoy) ya terminó.</summary>
public sealed record WhatsAppDueBroadcast(Guid Id, Guid TemplateId, IReadOnlyList<string> Variables, bool WindowEnded = false);

public sealed record WhatsAppBroadcastQueueRow(bool Coexistence, DateTime? TailAtUtc, int TailCount);

/// <summary>Una difusión sin terminar: cuándo empieza y hasta cuándo puede mandar.</summary>
public sealed record WhatsAppOpenBroadcastRow(Guid Id, int ScheduleRevision, DateTime StartUtc, DateTime DeadlineUtc);

/// <summary>
/// Una difusión con mensajes en la cola: su plantilla y su estado. La pausa se decide bajo el lock, con la regla de envío. Con
/// <paramref name="HeldByNumber"/>, la cola ya retuvo alguno al mandarlo porque su número no es el que manda ahora.
/// </summary>
public sealed record WhatsAppQueuedBroadcastRow(Guid BroadcastId, Guid TemplateId, WhatsAppBroadcastStatus Status, bool HeldByNumber = false);

/// <summary>Un número vigente de la organización con lo que decide si puede mandar una difusión y, si no, qué mostrar.</summary>
public sealed record WhatsAppBroadcastChannelRow(Guid Id, string PhoneNumberId, string? DisplayNumber, WhatsAppNumberStatus Status,
    DateTime? RestrictedUntilUtc, bool IsPermanentlyRestricted, byte[] EncryptedToken)
{
    public override string ToString() => nameof(WhatsAppBroadcastChannelRow);
}

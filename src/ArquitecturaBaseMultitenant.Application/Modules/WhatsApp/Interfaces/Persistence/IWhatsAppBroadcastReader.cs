using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// Las difusiones de la organización del claim con sus resultados. El estado de cada destinatario que salió se lee del
/// envío (outbox y la fila «accepted» de Meta): enviado, entregado, leído o fallido; respondió y se dio de baja, de la fila.
/// </summary>
public interface IWhatsAppBroadcastReader
{
    Task<PagedResult<WhatsAppBroadcastResponse>> ListAsync(WhatsAppBroadcastListRequest request, CancellationToken ct);
    Task<int> CountScheduledAsync(CancellationToken ct);
    Task<int> CountPausedAsync(CancellationToken ct);
    Task<WhatsAppBroadcastResponse?> FindAsync(Guid id, CancellationToken ct);
    Task<PagedResult<WhatsAppRecipientResponse>> ListRecipientsAsync(Guid broadcastId, WhatsAppBroadcastDetailRequest request, CancellationToken ct);
    /// <summary>Las difusiones que le salieron a un contacto, la más nueva primero.</summary>
    Task<PagedResult<WhatsAppContactBroadcastResponse>> ListForContactAsync(Guid contactId, WhatsAppContactBroadcastListRequest request, CancellationToken ct);
    /// <summary>La difusión que más tiempo lleva esperando para salir, o null.</summary>
    Task<WhatsAppDueBroadcast?> FindNextDueAsync(DateTime nowUtc, CancellationToken ct);
    /// <summary>Una difusión con algún mensaje que sigue en la cola sin reservar, o null.</summary>
    Task<Guid?> FindNextQueuedAsync(CancellationToken ct);
    /// <summary>Una difusión con mensajes en la cola cuyo canal ya no está sano para enviar, o null.</summary>
    Task<WhatsAppPauseBroadcastRow?> FindNextBlockedQueuedAsync(DateTime nowUtc, CancellationToken ct);
    /// <summary>A cuántos contactos distintos les salió una difusión desde esa fecha (el tope de Meta es por 24 horas).</summary>
    Task<int> CountContactsSentSinceAsync(DateTime sinceUtc, CancellationToken ct);
    /// <summary>Tope de coexistencia del número y último segundo con difusiones pendientes en la cola para continuarlo.</summary>
    Task<WhatsAppBroadcastQueueRow> FindQueueWindowAsync(Guid channelId, DateTime fromSecondUtc, CancellationToken ct);
}

public sealed record WhatsAppDueBroadcast(Guid Id, Guid TemplateId, IReadOnlyList<string> Variables);

public sealed record WhatsAppBroadcastQueueRow(bool Coexistence, DateTime? TailAtUtc, int TailCount);

public sealed record WhatsAppPauseBroadcastRow(Guid BroadcastId, Guid? ChannelId, WhatsAppBroadcastPauseReason Reason);

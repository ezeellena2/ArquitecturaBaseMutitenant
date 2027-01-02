using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>
/// Marca lo que una persona abrió o guardó, en la transacción de quien llama. Un aviso de Atención guarda solo cuándo se leyó y
/// una novedad lo lleva en su fila. Las otras pestañas se enteran al confirmar.
/// </summary>
internal sealed class NotificationReadWriter(INotificationReadReader reads, INotificationReadRepository writes,
    INoticeHistoryRepository history, ILiveNoticeOutbox liveNotices, TimeProvider clock)
{
    /// <summary>Un aviso agrupado que sumó algo después de leerse se vuelve a marcar con la fecha de ahora.</summary>
    internal async Task MarkAsync(Guid userId, NotificationItem item, CancellationToken ct)
    {
        var readAtUtc = (await reads.ListReadsAsync(userId, [item.Id], ct)).TryGetValue(item.Id, out var value) ? value : (DateTime?)null;
        if (readAtUtc >= item.OccurredAtUtc) return;
        if (readAtUtc is not null) await writes.DeleteAsync(userId, item.Id, ct);
        var mark = NotificationRead.Mark(userId, item.Id, clock.GetUtcNow().UtcDateTime);
        writes.Add(mark);
        liveNotices.Add(LiveNoticeAddress.User(userId), new LiveNotice(LiveNoticeKind.Account, mark.Id));
    }

    /// <summary>Cambia una novedad bloqueada de ese período. False si ya no está. Repetir el cambio no avisa de nuevo.</summary>
    internal async Task<bool> ChangeEntryAsync(Guid userId, Guid periodId, Guid entryId, Func<NoticeEntry, DateTime, bool> change,
        CancellationToken ct)
    {
        if (await history.GetForUpdateAsync(periodId, entryId, ct) is not { } entry) return false;
        if (change(entry, clock.GetUtcNow().UtcDateTime))
            liveNotices.Add(LiveNoticeAddress.User(userId), new LiveNotice(LiveNoticeKind.NoticeHistory, periodId));
        return true;
    }

    internal Task<int> DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken ct) =>
        writes.DeleteExpiredAsync(beforeUtc, batchSize, ct);
}

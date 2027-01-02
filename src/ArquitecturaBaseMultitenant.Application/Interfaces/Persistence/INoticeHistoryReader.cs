using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lee las novedades vigentes de un período. El período sale de la sesión y nunca del pedido.</summary>
public interface INoticeHistoryReader
{
    /// <summary>De qué tipos y orígenes hay novedades, para preguntarle a cada área qué puede ver la persona.</summary>
    Task<IReadOnlyList<NoticeOriginRow>> ListOriginsAsync(Guid periodId, DateTime nowUtc, CancellationToken ct);

    Task<CursorResult<NoticeEntryRow>> ListAsync(Guid periodId, IReadOnlyList<NoticeHistoryScope> scopes,
        ListNoticeEntriesRequest request, DateTime nowUtc, CancellationToken ct);

    Task<NoticeEntryRow?> FindAsync(Guid periodId, Guid entryId, DateTime nowUtc, CancellationToken ct);
}

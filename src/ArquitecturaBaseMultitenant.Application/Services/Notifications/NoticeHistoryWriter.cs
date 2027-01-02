using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Solo el núcleo determina el período vigente. El productor conserva el control de la transacción.</summary>
internal sealed class NoticeHistoryWriter(INoticeHistoryRepository repository, ITenantContext context,
    ILiveNoticeOutbox liveNotices) : INoticeHistoryWriter
{
    public async Task<bool> AddAsync(NoticeHistoryItem item, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(item);
        ct.ThrowIfCancellationRequested();
        // Un trabajo de fondo entra a la organización sin su clase: solo se rechaza el espacio personal.
        if (item.UserId == Guid.Empty || context.TenantKind == TenantKind.Personal
            || context.TenantId is not { } tenantId || tenantId == Guid.Empty) return false;

        var (member, days) = await repository.LockAsync(tenantId, item.UserId, ct);
        ct.ThrowIfCancellationRequested();
        if (context.TenantKind == TenantKind.Personal || context.TenantId != tenantId
            || member is not { Status: MemberStatus.Active } || member.UserId != item.UserId
            || member.PeriodId == Guid.Empty || member.MemberId == Guid.Empty) return false;

        var entry = NoticeEntry.Create(member.PeriodId, item.Kind, item.OccurrenceId, item.OriginId, item.SubjectId,
            item.OccurredAtUtc, days, item.Label, item.SubjectLabel);
        if (!await repository.TryAddAsync(tenantId, item.UserId, entry, ct)) return false;
        // La señal lleva el período: a otra organización de la misma cuenta no le llega.
        liveNotices.Add(LiveNoticeAddress.User(item.UserId), new LiveNotice(LiveNoticeKind.NoticeHistory, member.PeriodId));
        return true;
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>El buzón de una cuenta reúne sus organizaciones. La señal llega solo a la sesión del período en que pasó.</summary>
internal sealed class NoticeHistoryLiveNoticeGuard(NoticeHistoryBuilder history) : ILiveNoticeTopicGuard
{
    public bool Handles(LiveNoticeKind topic) => topic == LiveNoticeKind.NoticeHistory;

    public async Task<bool> IsVisibleAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery,
        CancellationToken cancellationToken) =>
        delivery.Address.Audience == LiveNoticeAudience.User && access == Access.Business && tenantId is not null
        && await history.FindPeriodAsync(userId, cancellationToken) == delivery.Notice.Id;
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

public interface ILiveNoticeService
{
    Task<ILiveNoticeSubscription> SubscribeAsync(IReadOnlyList<LiveNoticeAddress> addresses);

    Task<bool> CanReadAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery, CancellationToken cancellationToken);
}

using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;

/// <summary>El módulo dueño de un aviso comprueba los datos privados que conoce para entregarlo.</summary>
public interface ILiveNoticeTopicGuard
{
    bool Handles(LiveNoticeKind topic);

    Task<bool> IsVisibleAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery, CancellationToken cancellationToken);
}

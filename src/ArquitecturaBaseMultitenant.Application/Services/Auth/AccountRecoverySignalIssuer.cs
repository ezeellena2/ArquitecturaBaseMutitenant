using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Services.Auth;

/// <summary>Despierta el envío y la campana de los operadores después de registrar el pedido.</summary>
internal sealed class AccountRecoverySignalIssuer(IMessageQueue messageQueue, ILiveNoticeOutbox liveNotices)
{
    public async Task StageAsync(Guid recoveryId, CancellationToken ct)
    {
        await messageQueue.SendAsync(new NotifyAccountRecovery(null), ct);
        liveNotices.Add(LiveNoticeAddress.Platform, new LiveNotice(LiveNoticeKind.PlatformRecovery, recoveryId));
    }
}

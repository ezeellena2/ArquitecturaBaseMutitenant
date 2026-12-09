using System.Threading.Channels;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;

public interface ILiveNoticeFeed
{
    ILiveNoticeSubscription Subscribe(IReadOnlyList<LiveNoticeAddress> addresses);
}

public interface ILiveNoticeSubscription : IAsyncDisposable
{
    ChannelReader<LiveNoticeDelivery> Deliveries { get; }

    Task<bool> EnsureConnectedAsync(CancellationToken cancellationToken);

    bool ConnectionHadGap { get; }

    bool TakeOverflow();
}

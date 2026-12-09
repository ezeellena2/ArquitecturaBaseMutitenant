using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;

internal sealed class FakeLiveNoticeOutbox : ILiveNoticeOutbox
{
    public List<LiveNoticeDelivery> Notices { get; } = [];

    public void Add(LiveNoticeAddress address, LiveNotice notice) => Notices.Add(new LiveNoticeDelivery(address, notice));
}

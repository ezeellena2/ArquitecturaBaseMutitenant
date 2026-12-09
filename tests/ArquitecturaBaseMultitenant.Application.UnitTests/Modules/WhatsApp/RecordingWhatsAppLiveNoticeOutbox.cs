using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

internal sealed class RecordingWhatsAppLiveNoticeOutbox : ILiveNoticeOutbox
{
    internal List<(LiveNoticeAddress Address, LiveNotice Notice)> Items { get; } = [];

    public void Add(LiveNoticeAddress address, LiveNotice notice) => Items.Add((address, notice));
}

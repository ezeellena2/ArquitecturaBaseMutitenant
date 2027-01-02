using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Settings;

/// <summary>El plazo elegido se fija en cada alta, sin acortar ni extender una novedad anterior.</summary>
public sealed class NoticeHistoryRetentionTests
{
    [Theory]
    [InlineData(30)]
    [InlineData(365)]
    public void Only_new_entries_take_the_new_retention(int days)
    {
        var settings = PlatformSettings.Create(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1);
        var now = DateTime.UnixEpoch;
        NoticeEntry Create() => NoticeEntry.Create(Guid.CreateVersion7(), "formApproved", Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), now, settings.NoticeHistoryRetentionDays, "Compra", "S-82");
        var first = Create();
        Assert.True(first.SetSaved(true, now));
        Assert.True(settings.UpdateNoticeHistoryRetention(days).IsSuccess);
        Assert.Equal(now.AddDays(90), first.ExpiresAtUtc);
        Assert.Equal(now.AddDays(days), Create().ExpiresAtUtc);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(29)]
    [InlineData(366)]
    [InlineData(400)]
    public void An_invalid_change_keeps_the_last_accepted_value(int invalid)
    {
        var settings = PlatformSettings.Create(ConsumerSignupMode.Open, BusinessSignupMode.Open, 1);
        Assert.True(settings.UpdateNoticeHistoryRetention(45).IsSuccess);
        var change = settings.UpdateNoticeHistoryRetention(invalid);
        Assert.True(change.IsFailure);
        Assert.Equal(SettingsErrors.InvalidPlatformConfiguration.Code, change.Error.Code);
        Assert.Equal(45, settings.NoticeHistoryRetentionDays);
    }
}

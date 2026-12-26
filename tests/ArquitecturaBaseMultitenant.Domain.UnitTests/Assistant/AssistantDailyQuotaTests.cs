using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Assistant;

public sealed class AssistantDailyQuotaTests
{
    [Fact]
    public void A_day_counts_until_its_latest_end_and_an_earlier_one_never_shortens_it()
    {
        var day = new DateOnly(2026, 10, 10);
        var early = new DateTime(2026, 10, 11, 3, 0, 0, DateTimeKind.Utc);
        var late = early.AddHours(5);
        var platform = AssistantPlatformKeyDailyQuota.Create(Guid.CreateVersion7(), null, day);
        var own = AssistantOwnKeyDailyQuota.Create(Guid.CreateVersion7(), day);
        Assert.Null(platform.ExpiresAtUtc);
        Assert.Null(own.ExpiresAtUtc);

        foreach (var (endUtc, expected) in new[] { (early, early), (late, late), (early, late) })
        {
            platform.KeepUntil(endUtc);
            own.KeepUntil(endUtc);
            Assert.Equal(expected, platform.ExpiresAtUtc);
            Assert.Equal(expected, own.ExpiresAtUtc);
        }

        Assert.Throws<ArgumentException>(() => own.KeepUntil(DateTime.SpecifyKind(late, DateTimeKind.Unspecified)));
    }
}

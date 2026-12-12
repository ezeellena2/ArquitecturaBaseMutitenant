using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

public sealed class WindowQuotaCounterTests
{
    [Fact]
    public void Technical_windows_have_fixed_utc_boundaries_and_distinct_keys()
    {
        var now = new DateTimeOffset(2026, 12, 12, 14, 29, 15, 418, TimeSpan.Zero);
        var clock = new FakeTimeProvider(now);
        var resolver = new WindowQuotaWindowResolver(new TimeZoneService(clock), clock);
        var second = resolver.CurrentUtcSecond();
        var minute = resolver.CurrentUtcMinute();

        Assert.Equal(new DateTime(2026, 12, 12, 14, 29, 15, DateTimeKind.Utc), second.StartUtc);
        Assert.Equal(second.StartUtc.AddSeconds(1), second.EndUtc);
        Assert.Equal(new DateTime(2026, 12, 12, 14, 29, 0, DateTimeKind.Utc), minute.StartUtc);
        Assert.Equal(minute.StartUtc.AddMinutes(1), minute.EndUtc);
        Assert.NotEqual(second.Key, minute.Key);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(minute, resolver.CurrentUtcMinute());
        Assert.NotEqual(second.Key, resolver.CurrentUtcSecond().Key);
    }

    [Theory]
    [InlineData(3, 29, 23)]
    [InlineData(10, 25, 25)]
    public void Civil_day_advances_at_local_midnight_on_summer_time_changes(int month, int day, int hours)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, month, day, 12, 0, 0, TimeSpan.Zero));
        var resolver = new WindowQuotaWindowResolver(new TimeZoneService(clock), clock);
        var oldWindow = resolver.CurrentCivilDay("Europe/Madrid");

        Assert.Equal(DateTimeKind.Utc, oldWindow.StartUtc.Kind);
        Assert.Equal(TimeSpan.FromHours(hours), oldWindow.EndUtc - oldWindow.StartUtc);
        Assert.Equal(oldWindow.Key, resolver.CurrentCivilDay("UTC").Key);

        clock.SetUtcNow(new DateTimeOffset(oldWindow.EndUtc));
        var newWindow = resolver.CurrentCivilDay("Europe/Madrid");
        Assert.Equal(oldWindow.EndUtc, newWindow.StartUtc);
        Assert.NotEqual(oldWindow.Key, newWindow.Key);
    }
}

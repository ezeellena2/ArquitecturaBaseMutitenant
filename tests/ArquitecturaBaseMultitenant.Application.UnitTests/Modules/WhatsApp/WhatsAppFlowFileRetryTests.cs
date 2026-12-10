using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowFileRetryTests
{
    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(3, 120)]
    [InlineData(7, 1920)]
    [InlineData(8, 3600)]
    [InlineData(18, 3600)]
    public void File_retries_start_at_thirty_seconds_and_cap_at_one_hour(int attempts, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), WhatsAppFlowReplySchedule.NextFileDelay(attempts, TimeSpan.Zero));

    [Fact]
    public void Reject_only_after_five_failures_and_a_full_day()
    {
        var day = TimeSpan.FromDays(1);
        Assert.Equal(TimeSpan.FromSeconds(240), WhatsAppFlowReplySchedule.NextFileDelay(4, day));
        Assert.Equal(TimeSpan.FromSeconds(1), WhatsAppFlowReplySchedule.NextFileDelay(5, day - TimeSpan.FromSeconds(1)));
        Assert.Null(WhatsAppFlowReplySchedule.NextFileDelay(5, day));
    }
}

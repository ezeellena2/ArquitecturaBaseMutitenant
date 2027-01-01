using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>La consulta de uso debe pedir el período civil de la organización de prueba, incluso en el cambio de año.</summary>
public sealed class AssistantUsageMonthTests
{
    [Fact]
    public void Business_usage_changes_month_at_local_midnight()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2027, 1, 1, 2, 35, 11, TimeSpan.Zero));
        var zones = new TimeZoneService(clock);
        var usageUtc = clock.GetUtcNow().UtcDateTime;
        Assert.Equal("2026-12", AssistantTurnTestSession.OrganizationUsageMonth(zones, usageUtc));

        clock.SetUtcNow(new DateTimeOffset(2027, 1, 1, 3, 0, 0, TimeSpan.Zero));
        Assert.Equal("2027-01", AssistantTurnTestSession.OrganizationUsageMonth(zones, clock.GetUtcNow().UtcDateTime));
        Assert.Equal("2026-12", AssistantTurnTestSession.OrganizationUsageMonth(zones, usageUtc));
    }
}

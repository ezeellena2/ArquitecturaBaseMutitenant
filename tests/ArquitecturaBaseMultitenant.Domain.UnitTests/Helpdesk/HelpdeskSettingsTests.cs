using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>S1. Los topes son globales y un cambio inválido conserva la configuración completa.</summary>
public sealed class HelpdeskSettingsTests
{
    [Fact]
    public void First_use_has_the_approved_defaults_and_requires_platform_auditing()
    {
        var settings = HelpdeskSettings.Create();

        Assert.Equal((10, 5, 5, 90, 365), Values(settings));
        Assert.NotEqual(Guid.Empty, settings.Id);
        Assert.Equal(HelpdeskSettings.SingletonId, settings.Id);
        Assert.Equal(settings.Id, HelpdeskSettings.Create().Id);
        Assert.Equal(0u, Assert.IsAssignableFrom<IVersioned>(settings).Version);
        var audited = Assert.IsAssignableFrom<IGlobalSecurityAudited>(settings);
        Assert.Equal(SecurityEventType.PlatformSettingsChanged, audited.SecurityEventType);
        Assert.Null(audited.SecurityEventTargetTenantId);
    }

    [Fact]
    public void Daily_incident_limit_allows_zero_and_an_older_edit_preserves_the_saved_value()
    {
        var settings = HelpdeskSettings.Create();
        Assert.Equal(20, settings.DailyIncidentLimit);
        Assert.True(settings.Update(10, 5, 5, 90, 365, dailyIncidentLimit: 0).IsSuccess);
        Assert.True(settings.Update(12, 5, 5, 90, 365, confirmationDays: 8).IsSuccess);
        Assert.Equal(0, settings.DailyIncidentLimit);

        Assert.True(settings.Update(13, 5, 5, 90, 365, dailyIncidentLimit: -1).IsFailure);
        Assert.Equal((12, 8, 0), (settings.RequestsPerHour, settings.ConfirmationDays, settings.DailyIncidentLimit));
    }

    [Theory]
    [InlineData(1, 0, 1, 30, 180)]
    [InlineData(100, 10, 10, 365, 730)]
    [InlineData(12, 7, 3, 240, 240)]
    public void Limits_are_inclusive_and_both_retention_periods_can_match(
        int hourly, int captures, int megabytes, int closed, int inactive)
    {
        var settings = HelpdeskSettings.Create();

        var result = settings.Update(hourly, captures, megabytes, closed, inactive);

        Assert.True(result.IsSuccess);
        Assert.Equal((hourly, captures, megabytes, closed, inactive), Values(settings));
        Assert.Equal(0u, settings.Version);
    }

    [Theory]
    [InlineData(0, 5, 5, 90, 365)]
    [InlineData(101, 5, 5, 90, 365)]
    [InlineData(10, -1, 5, 90, 365)]
    [InlineData(10, 11, 5, 90, 365)]
    [InlineData(10, 5, 0, 90, 365)]
    [InlineData(10, 5, 11, 90, 365)]
    [InlineData(10, 5, 5, 29, 365)]
    [InlineData(10, 5, 5, 366, 500)]
    [InlineData(10, 5, 5, 90, 179)]
    [InlineData(10, 5, 5, 90, 731)]
    [InlineData(10, 5, 5, 241, 240)]
    public void Invalid_limit_or_shorter_inactive_retention_rejects_the_whole_edit(
        int hourly, int captures, int megabytes, int closed, int inactive)
    {
        var settings = HelpdeskSettings.Create();
        Assert.True(settings.Update(22, 4, 8, 120, 300).IsSuccess);

        var result = settings.Update(hourly, captures, megabytes, closed, inactive);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        Assert.Equal((22, 4, 8, 120, 300), Values(settings));
    }

    private static (int, int, int, int, int) Values(HelpdeskSettings settings) =>
        (settings.RequestsPerHour, settings.MaxCaptures, settings.MaxCaptureMegabytes,
            settings.ClosedRetentionDays, settings.InactiveRetentionDays);
}

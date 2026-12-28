using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Features;

public sealed class TenantFeatureTests
{
    private static readonly DateTime NowUtc = new(2026, 10, 3, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Trial_is_disabled_at_the_exact_expiry_boundary()
    {
        var feature = TenantFeature.Create(Guid.NewGuid(), "test-feature", true, TenantFeatureSource.Trial, NowUtc).Value;
        Assert.True(feature.IsEnabledAt(NowUtc.AddTicks(-1)));
        Assert.False(feature.IsEnabledAt(NowUtc));
        Assert.False(feature.IsEnabledAt(NowUtc.AddTicks(1)));
    }

    [Fact]
    public void Continuous_use_keeps_its_start_and_only_a_real_interruption_changes_the_period()
    {
        var end = NowUtc.AddDays(5);
        var day = DateOnly.FromDateTime(end);
        var row = TenantFeature.Create(Guid.NewGuid(), "demo", true, TenantFeatureSource.Trial, end, day, NowUtc).Value;
        Assert.Equal(NowUtc, row.EnabledSinceUtc);
        Assert.True(row.Update(true, TenantFeatureSource.Manual, end, day, NowUtc.AddHours(1)).IsSuccess);
        Assert.Equal(NowUtc, row.EnabledSinceUtc);
        var stoppedAt = NowUtc.AddHours(2);
        Assert.True(row.Update(false, TenantFeatureSource.Manual, null, null, stoppedAt).IsSuccess);
        Assert.True(row.Update(false, TenantFeatureSource.Manual, null, null, stoppedAt.AddDays(1)).IsSuccess);
        Assert.Equal(stoppedAt, row.EndedAtUtc);
        Assert.Equal(day, row.ExpiresOn);
        Assert.Equal(end, row.ExpiresAtUtc);
        var restarted = stoppedAt.AddDays(2);
        Assert.True(row.Update(true, TenantFeatureSource.Manual, null, null, restarted).IsSuccess);
        Assert.Equal(restarted, row.EnabledSinceUtc);
        Assert.Null(row.EndedAtUtc);
        Assert.Null(row.ExpiresAtUtc);
    }

    [Fact]
    public void Disabling_after_expiry_does_not_move_the_end_or_invent_a_manual_cutoff()
    {
        var day = DateOnly.FromDateTime(NowUtc);
        var row = TenantFeature.Create(Guid.NewGuid(), "demo", true, TenantFeatureSource.Approved,
            NowUtc, day, NowUtc.AddDays(-1)).Value;
        Assert.True(row.Update(false, TenantFeatureSource.Approved, null, null, NowUtc.AddDays(2)).IsSuccess);
        Assert.Equal(day, row.ExpiresOn);
        Assert.Equal(NowUtc, row.ExpiresAtUtc);
        Assert.Null(row.EndedAtUtc);
        var newStart = NowUtc.AddDays(3);
        Assert.True(row.Update(true, TenantFeatureSource.Approved, null, null, newStart).IsSuccess);
        Assert.Equal(newStart, row.EnabledSinceUtc);
    }

    [Fact]
    public void Invalid_updates_do_not_change_the_existing_grant()
    {
        var feature = TenantFeature.Create(Guid.NewGuid(), "test-feature", true, TenantFeatureSource.Plan, null).Value;
        Assert.True(feature.Update(false, TenantFeatureSource.Trial, null).IsFailure);
        Assert.True(feature.Update(false, (TenantFeatureSource)999, null).IsFailure);
        Assert.True(feature.Enabled);
        Assert.Equal(TenantFeatureSource.Plan, feature.Source);
        Assert.Null(feature.ExpiresAtUtc);
        Assert.True(feature.IsEnabledAt(NowUtc));
    }

    [Fact]
    public void Manual_disable_and_non_utc_instants_are_respected()
    {
        var feature = TenantFeature.Create(Guid.NewGuid(), "test-feature", true, TenantFeatureSource.Manual, null).Value;
        Assert.True(feature.Update(false, TenantFeatureSource.Manual, null).IsSuccess);
        Assert.False(feature.IsEnabledAt(NowUtc));
        Assert.Throws<ArgumentException>(() => feature.Update(true, TenantFeatureSource.Trial, DateTime.SpecifyKind(NowUtc, DateTimeKind.Unspecified)));
    }

    [Fact]
    public void Definitions_keep_consumer_and_business_scopes_separate_and_the_template_catalog_empty()
    {
        var business = new FeatureDefinition("test-business", FeatureScope.Business, DefaultEnabled: false);
        Assert.True(business.Supports(TenantKind.Business));
        Assert.False(business.Supports(TenantKind.Personal));
        var both = new FeatureDefinition("test-shared", FeatureScope.Both, DefaultEnabled: false);
        Assert.True(both.Supports(TenantKind.Business));
        Assert.True(both.Supports(TenantKind.Personal));
        Assert.Empty(Domain.Features.Features.All);
    }
}

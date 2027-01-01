using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>Conserva la promesa de prueba y la vigencia de catálogo que se volvieron a leer antes del aviso.</summary>
public sealed class ModuleNoticeDatesTests
{
    private const string BuenosAires = "America/Argentina/Buenos_Aires";

    [Theory]
    [InlineData(14, 15, 3, BuenosAires)]
    [InlineData(15, 16, 3, BuenosAires)]
    [InlineData(15, 15, 15, "Asia/Tokyo")]
    public void Trial_uses_the_promised_day_and_zone_until_the_exclusive_cut(
        int lastDay, int utcDay, int utcHour, string zone)
    {
        var module = new FeatureDefinition("fixture", FeatureScope.Business, false);
        var end = new DateTime(2027, 1, utcDay, utcHour, 0, 0, DateTimeKind.Utc);
        var trial = (TrialId: Guid.NewGuid(), EndsOn: new DateOnly(2027, 1, lastDay), TimeZoneId: zone, EndsAtUtc: end);
        var due = Manager(end);

        Assert.False(Manager(end.AddTicks(-1)).TrialEnded(module, [], trial, trial, false));
        Assert.True(due.TrialEnded(module, [], trial, trial, false));
        Assert.True(Manager(end.AddDays(1)).TrialEnded(module, [], trial, trial, false));
        Assert.False(due.TrialEnded(module, [], trial, trial with { EndsOn = trial.EndsOn.AddDays(1) }, false));
        Assert.False(due.TrialEnded(module, [], trial, trial with { TimeZoneId = "America/Lima" }, false));
        var incomplete = trial with { TimeZoneId = "" };
        Assert.False(due.TrialEnded(module, [], incomplete, incomplete, false));
    }

    [Fact]
    public void Price_rechecks_the_global_midnight_and_the_notice_terms_for_each_contract()
    {
        var starts = new DateTime(2027, 1, 15, 3, 0, 0, DateTimeKind.Utc);
        var price = (PriceId: Guid.NewGuid(), SubscriptionId: Guid.NewGuid(),
            Amount: new Money(10.25m, CurrencyCode.Create("ARS").Value), StartsOn: new DateOnly(2027, 1, 15),
            TimeZoneId: BuenosAires, StartsAtUtc: starts, NoticeDays: 8, NoticeDueAtUtc: starts.AddDays(-8));
        var due = Manager(price.NoticeDueAtUtc);
        var another = price with { SubscriptionId = Guid.NewGuid() };

        Assert.False(Manager(price.NoticeDueAtUtc.AddTicks(-1)).PriceChanging(price, price));
        Assert.True(due.PriceChanging(price, price));
        Assert.False(due.PriceChanging(price, price with { StartsOn = price.StartsOn.AddDays(1) }));
        Assert.False(due.PriceChanging(price, price with { TimeZoneId = "Asia/Tokyo" }));
        Assert.False(due.PriceChanging(price, price with { NoticeDays = 9 }));
        var incomplete = price with { StartsOn = default };
        Assert.False(due.PriceChanging(incomplete, incomplete));
        Assert.False(due.PriceChanging(price, price with { NoticeDueAtUtc = price.NoticeDueAtUtc.AddDays(-1) }));
        foreach (var instant in new[] { starts.AddTicks(-1), starts, starts.AddTicks(1) })
        {
            Assert.True(Manager(instant).PriceChanging(price, price));
            Assert.True(Manager(instant).PriceChanging(another, another));
            Assert.False(Manager(instant).PriceChanging(price, another));
        }
    }

    private static ModuleNoticePolicy Manager(DateTime nowUtc) =>
        new(TenantStatus.Active, MemberStatus.Active, [Permissions.Modules.Manage], nowUtc);
}

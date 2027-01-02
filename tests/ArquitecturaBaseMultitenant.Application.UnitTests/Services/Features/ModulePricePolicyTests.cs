using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>Precios mensuales de catálogo ya publicados con el instante de entrada en vigencia sellado.</summary>
public sealed class ModulePricePolicyTests
{
    private static readonly CurrencyCode Pesos = CurrencyCode.Create("ARS").Value;
    private static readonly DateTime StartUtc = new(2027, 2, 1, 3, 0, 0, DateTimeKind.Utc);
    private static readonly ModulePriceRow February = new(Guid.NewGuid(), "fixture", new Money(125.75m, Pesos),
        new DateOnly(2027, 2, 1), StartUtc, [new ModuleLimitCeiling("fixture.days", 5, null)]);
    private static readonly ModulePriceRow March = new(Guid.NewGuid(), "fixture", new Money(149.99m, Pesos),
        new DateOnly(2027, 3, 1), StartUtc.AddMonths(1), [new ModuleLimitCeiling("fixture.days", 9, null)]);

    [Fact]
    public void Two_future_prices_only_announce_the_nearest_without_advancing_to_the_utc_calendar_day()
    {
        var prices = ModulePricePolicy.Select("fixture", [March, February], Pesos, StartUtc.AddTicks(-1));

        Assert.Null(prices.Current);
        Assert.Same(February, prices.Next);
    }

    [Fact]
    public void The_published_instant_switches_the_price_and_its_included_limits_together()
    {
        var before = ModulePricePolicy.Select("fixture", [March, February], Pesos, March.StartsAtUtc.AddTicks(-1));
        var after = ModulePricePolicy.Select("fixture", [February, March], Pesos, March.StartsAtUtc);

        Assert.Same(February, before.Current);
        Assert.Same(March, before.Next);
        Assert.NotNull(after.Current);
        Assert.Same(March, after.Current);
        Assert.Null(after.Next);
        Assert.Equal(new Money(149.99m, Pesos), after.Current.Amount);
        Assert.Equal(9, Assert.Single(after.Current.Limits).Count);
        Assert.Equal(new DateOnly(2027, 3, 1), after.Current.StartsOn);
    }

    [Fact]
    public void Another_module_never_supplies_the_missing_current_or_next_price()
    {
        var prices = ModulePricePolicy.Select("other", [February, March], Pesos, StartUtc);

        Assert.Null(prices.Current);
        Assert.Null(prices.Next);
    }

    [Fact]
    public void Ambiguous_instants_are_not_treated_as_utc()
    {
        var unspecified = DateTime.SpecifyKind(StartUtc, DateTimeKind.Unspecified);
        var invalid = February with { StartsAtUtc = unspecified };

        Assert.Throws<InvalidOperationException>(() => ModulePricePolicy.Select("fixture", [invalid], Pesos, StartUtc));
        Assert.Throws<InvalidOperationException>(() => ModulePricePolicy.Select("fixture", [February], Pesos, unspecified));
    }

    [Fact]
    public void A_wrong_billing_currency_cannot_be_presented_as_the_offered_monthly_price()
    {
        var invalid = March with { Amount = new Money(149.99m, CurrencyCode.Create("USD").Value) };

        Assert.Throws<InvalidOperationException>(() => ModulePricePolicy.Select("fixture", [February, invalid], Pesos, StartUtc));
    }
}

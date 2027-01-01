using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>Topes con lecturas ficticias de una clave, sin persistencia ni reloj del sistema.</summary>
public sealed class ModuleLimitPolicyTests
{
    private static readonly DateTime EndUtc = new(2027, 1, 3, 3, 0, 0, DateTimeKind.Utc);
    private static readonly ModuleLimitDefinition Days = new("fixture.days", ModuleLimitKind.Count, 90, 1);
    private static readonly ModuleLimitCeiling Maximum = new(Days.Key, 2000, null) { Default = Days.Default };
    private static readonly ModuleLimitCeiling Plan = new(Days.Key, 500, null);
    private static readonly ModuleLimitCeiling Special = new(Days.Key, 800, null);

    [Theory]
    [InlineData(-1, 2000, 800)]
    [InlineData(0, 2000, 500)]
    [InlineData(-1, 350, 350)]
    [InlineData(0, 350, 350)]
    public void Override_wins_until_its_exclusive_end_but_never_exceeds_platform(int ticks, int maximum, int expected)
    {
        var result = ModuleLimitPolicy.Resolve(Days, Maximum with { Count = maximum },
            (Plan, EndUtc.AddDays(1), null), (Special, EndUtc), EndUtc.AddTicks(ticks));

        Assert.Equal(expected, result.Count);
        Assert.Equal(90, result.Effective(null));
        Assert.Equal(25, result.Effective(25));
        Assert.Equal(expected, result.Effective(1500));
    }

    [Fact]
    public void Coverage_includes_grace_and_neither_end_is_inclusive()
    {
        Assert.Equal(500, ModuleLimitPolicy.Resolve(Days, Maximum, (Plan, EndUtc, null), null, EndUtc.AddTicks(-1)).Count);
        Assert.Equal(Maximum, ModuleLimitPolicy.Resolve(Days, Maximum, (Plan, EndUtc, null), null, EndUtc));
        Assert.Equal(500, ModuleLimitPolicy.Resolve(Days, Maximum, (Plan, EndUtc, EndUtc.AddTicks(1)), null, EndUtc).Count);
        Assert.Equal(Maximum, ModuleLimitPolicy.Resolve(Days, Maximum, (Plan, EndUtc.AddDays(-1), EndUtc), null, EndUtc));
    }

    [Fact]
    public void Without_a_paid_plan_only_an_active_override_can_reduce_the_maximum()
    {
        Assert.Equal(Maximum, ModuleLimitPolicy.Resolve(Days, Maximum, null, null, EndUtc));
        Assert.Equal(800, ModuleLimitPolicy.Resolve(Days, Maximum, null, (Special, null), EndUtc).Count);
        Assert.Equal(Maximum, ModuleLimitPolicy.Resolve(Days, Maximum, null, (Special, EndUtc), EndUtc));
        Assert.Equal(1, ModuleLimitPolicy.Resolve(Days, Maximum, null, (Special with { Count = 1 }, null), EndUtc).Effective(null));
    }

    [Fact]
    public void Invalid_readings_never_silently_grant_a_larger_limit()
    {
        var wrongKey = Special with { Key = "fixture.other" };
        var wrongKind = Special with { Count = null, Amount = new Money(5m, CurrencyCode.Create("USD").Value) };

        Assert.Throws<InvalidOperationException>(() => ModuleLimitPolicy.Resolve(Days, wrongKey, null, null, EndUtc));
        Assert.Throws<InvalidOperationException>(() => ModuleLimitPolicy.Resolve(Days, Maximum with { Count = 0 }, null, null, EndUtc));
        Assert.Throws<InvalidOperationException>(() => ModuleLimitPolicy.Resolve(Days, Maximum, null, (wrongKey, null), EndUtc));
        Assert.Throws<InvalidOperationException>(() => ModuleLimitPolicy.Resolve(Days, Maximum, null, (wrongKind, null), EndUtc));
        Assert.Throws<InvalidOperationException>(() => ModuleLimitPolicy.Resolve(Days, Maximum, (Plan with { Count = 0 }, EndUtc.AddDays(1), null), null, EndUtc));
    }

    [Fact]
    public void Money_keeps_currency_and_precision_and_cannot_be_compared_across_currencies()
    {
        var definition = new ModuleLimitDefinition("fixture.budget", ModuleLimitKind.Amount, null, null);
        var usd = CurrencyCode.Create("USD").Value;
        var maximum = new ModuleLimitCeiling(definition.Key, null, new Money(1.0834m, usd));
        var lower = maximum with { Amount = new Money(1.0833m, usd) };
        var other = maximum with { Amount = new Money(1m, CurrencyCode.Create("ARS").Value) };

        Assert.Equal(lower, ModuleLimitPolicy.Resolve(definition, maximum, (lower, EndUtc.AddDays(1), null), null, EndUtc));
        Assert.Equal(lower, ModuleLimitPolicy.Resolve(definition, lower, null, (maximum, null), EndUtc));
        Assert.Throws<InvalidOperationException>(() => ModuleLimitPolicy.Resolve(definition, maximum, null, (other, null), EndUtc));
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>El contrato identifica el precio cubierto aunque el catálogo ya publique otra versión.</summary>
public sealed class ModuleCoverageTests
{
    private const string Key = "fixture.days";
    private static readonly DateTime Start = new(2027, 1, 1, 3, 0, 0, DateTimeKind.Utc);
    private static readonly Money Price = new(50m, CurrencyCode.Create("ARS").Value);
    private static readonly ModulePriceRow Paid = new(Guid.NewGuid(), "fixture", Price, new DateOnly(2027, 1, 1), Start,
        [new(Key, 40, null)]);
    private static readonly ModulePriceRow Current = new(Guid.NewGuid(), "fixture", Price, new DateOnly(2027, 2, 1),
        Start.AddDays(31), [new(Key, 75, null)]);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Covered_revision_survives_a_new_price_and_grace_but_does_not_grant_a_plan_to_another_organization()
    {
        var owner = Guid.NewGuid();
        var end = Start.AddDays(32);
        var clock = new FakeTimeProvider(new DateTimeOffset(end.AddTicks(-1)));
        var reader = new Reader(new(owner, "fixture", Paid.Id, end, end.AddDays(1)));
        var resolver = new ModuleLimitResolver([new Contributor()], reader, clock);

        Assert.Equal(40, (await resolver.ResolveAsync(Key, owner, Ct)).Count);
        Assert.Equal(100, (await resolver.ResolveAsync(Key, Guid.NewGuid(), Ct)).Count);
        clock.Advance(TimeSpan.FromTicks(1));
        Assert.Equal(40, (await resolver.ResolveManyAsync([Key], owner, Ct))[Key].Count);
        clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(100, (await resolver.ResolveAsync(Key, owner, Ct)).Count);
    }

    [Fact]
    public void Cannot_resolve_a_missing_foreign_or_ambiguous_covered_revision()
    {
        var owner = Guid.NewGuid();
        var contract = new ModuleCoverageRow(owner, "fixture", Paid.Id, Start.AddDays(32), null);
        Assert.Throws<InvalidOperationException>(() => ModuleCoverageBuilder.Build(owner, [Key], [contract], [Current], []));
        Assert.Throws<InvalidOperationException>(() => ModuleCoverageBuilder.Build(Guid.NewGuid(), [Key], [contract], [Paid], []));
        Assert.Throws<InvalidOperationException>(() => ModuleCoverageBuilder.Build(owner, [Key], [contract],
            [Paid with { FeatureKey = "other" }], []));
        Assert.Throws<InvalidOperationException>(() => ModuleCoverageBuilder.Build(owner, [Key], [contract, contract], [Paid], []));
        Assert.Throws<InvalidOperationException>(() => ModuleCoverageBuilder.Build(owner, [Key], [], [],
            [new(Guid.NewGuid(), new(Key, 12, null), null)]));
    }

    [Fact]
    public void A_shared_prefix_is_not_a_contract_for_the_nested_module()
    {
        var owner = Guid.NewGuid();
        const string nestedKey = "fixture.extra.days";
        var foreign = Paid with { Limits = [new(nestedKey, 40, null)] };
        Assert.Throws<InvalidOperationException>(() => ModuleCoverageBuilder.Build(owner, [nestedKey],
            [new(owner, "fixture", Paid.Id, Start.AddDays(32), null)], [foreign], []));
    }

    [Fact]
    public void Override_keeps_its_own_cut_and_a_key_without_a_plan_is_explicit()
    {
        var owner = Guid.NewGuid();
        var end = Start.AddDays(32);
        var rows = ModuleCoverageBuilder.Build(owner, [Key, "fixture.other"],
            [new(owner, "fixture", Paid.Id, end, null)], [Paid], [new(owner, new(Key, 10, null), Start.AddDays(2))]);
        var days = Assert.Single(rows, row => row.Key == Key);
        Assert.Equal(40, days.Plan?.Limit.Count);
        Assert.Equal(10, days.Special?.Limit.Count);
        Assert.Equal(Start.AddDays(2), days.Special?.ExpiresAtUtc);
        Assert.Null(Assert.Single(rows, row => row.Key == "fixture.other").Plan);
    }

    private sealed class Reader(ModuleCoverageRow covered) : IOrganizationModuleLimitReader
    {
        public Task<IReadOnlyList<OrganizationModuleLimitRow>> ListAsync(Guid organizationId, IReadOnlyCollection<string> keys,
            CancellationToken ct) => Task.FromResult(ModuleCoverageBuilder.Build(organizationId, keys,
                covered.OrganizationId == organizationId ? [covered] : [], [Current, Paid], []));
    }

    private sealed class Contributor : IModuleLimitContributor
    {
        public IReadOnlyList<ModuleLimitDefinition> Limits => [new(Key, ModuleLimitKind.Count, 30, 1)];

        public Task<ModuleLimitValue> ReadPlatformMaximumAsync(string key, CancellationToken cancellationToken) =>
            Task.FromResult(new ModuleLimitValue(100, null));
    }
}

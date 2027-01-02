using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Features;

/// <summary>Relee derechos y condiciones simuladas antes de avisar, sin historial ni envíos.</summary>
public sealed class ModuleNoticePolicyTests
{
    private static readonly FeatureDefinition Module = new("fixture", FeatureScope.Business, false);
    private static readonly DateOnly LastDay = new(2027, 1, 12);
    private static readonly DateTime EndUtc = new(2027, 1, 13, 3, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DueUtc = EndUtc.AddDays(-8);
    private const string Zone = "America/Argentina/Buenos_Aires";
    private static readonly (Guid TrialId, DateOnly EndsOn, string TimeZoneId, DateTime EndsAtUtc) Trial =
        (Guid.NewGuid(), LastDay, Zone, EndUtc);
    private static readonly (Guid PriceId, Guid SubscriptionId, Money Amount, DateOnly StartsOn, string TimeZoneId,
        DateTime StartsAtUtc, int NoticeDays, DateTime NoticeDueAtUtc) Price =
        (Guid.NewGuid(), Guid.NewGuid(), new Money(10.25m, CurrencyCode.Create("ARS").Value),
            LastDay.AddDays(1), Zone, EndUtc, 8, DueUtc);
    private static readonly TenantFeatureRow Grant = new(Module.Key, true, TenantFeatureSource.Approved, EndUtc, 1, LastDay);

    [Fact]
    public void Another_route_extends_access_and_cancels_both_warnings()
    {
        var extension = Grant with { Source = TenantFeatureSource.Manual, ExpiresOn = LastDay.AddDays(1), ExpiresAtUtc = EndUtc.AddDays(1) };
        TenantFeatureRow[] grants = [Grant, extension];

        Assert.False(ForManager(DueUtc).AccessEnding(Module, grants, LastDay, DueUtc));
        Assert.Null(ForManager(EndUtc).AccessEnded(Module, grants, EndUtc));
    }

    [Fact]
    public void Ending_uses_the_rechecked_last_civil_day_and_the_supplied_due_instant()
    {
        Assert.False(ForManager(DueUtc.AddTicks(-1)).AccessEnding(Module, [Grant], LastDay, DueUtc));
        Assert.True(ForManager(DueUtc).AccessEnding(Module, [Grant], LastDay, DueUtc));
        Assert.True(ForManager(EndUtc.AddTicks(-1)).AccessEnding(Module, [Grant], LastDay, DueUtc));
        Assert.False(ForManager(EndUtc).AccessEnding(Module, [Grant], LastDay, DueUtc));
        Assert.False(ForManager(DueUtc).AccessEnding(Module, [Grant], LastDay.AddDays(1), DueUtc));
        var unlimited = Grant with { Source = TenantFeatureSource.Subscription, ExpiresAtUtc = null, ExpiresOn = null };
        Assert.False(ForManager(DueUtc).AccessEnding(Module, [Grant, unlimited], LastDay, DueUtc));
        Assert.True(ForManager(DueUtc).AccessEnding(Module, [Grant, unlimited with { Key = "other" }], LastDay, DueUtc));
    }

    [Fact]
    public void Only_the_last_actual_cut_counts_even_when_the_worker_arrives_late()
    {
        var later = EndUtc.AddDays(2);
        var manual = Grant with { Enabled = false, EndedAtUtc = DueUtc };
        var replacement = Grant with { Source = TenantFeatureSource.Manual };

        Assert.Null(ForManager(EndUtc.AddTicks(-1)).AccessEnded(Module, [Grant], EndUtc));
        Assert.Equal(ModuleEndReason.Date, ForManager(EndUtc).AccessEnded(Module, [Grant], EndUtc));
        Assert.Equal(ModuleEndReason.Platform, ForManager(later).AccessEnded(Module, [manual], DueUtc));
        Assert.Null(ForManager(later).AccessEnded(Module, [manual], EndUtc));
        Assert.Null(ForManager(later).AccessEnded(Module, [manual, replacement], DueUtc));
        Assert.Equal(ModuleEndReason.Date, ForManager(later).AccessEnded(Module, [manual, replacement], EndUtc));
        Assert.Null(ForManager(later).AccessEnded(Module, [Grant with { Key = "other" }], EndUtc));
        Assert.Null(ForManager(later).AccessEnded(Module, [], EndUtc));
    }

    [Fact]
    public void Trial_requires_the_same_pending_trial_and_expiry_without_a_subscription_or_another_grant()
    {
        var trial = Trial;
        var late = ForManager(EndUtc.AddDays(1));
        var manual = Grant with { Source = TenantFeatureSource.Manual, ExpiresAtUtc = null, ExpiresOn = null };

        Assert.False(ForManager(EndUtc.AddTicks(-1)).TrialEnded(Module, [], trial, trial, false));
        Assert.True(ForManager(EndUtc).TrialEnded(Module, [], trial, trial, false));
        Assert.True(late.TrialEnded(Module, [], trial, trial, false));
        Assert.False(late.TrialEnded(Module, [], trial, null, false));
        var missing = trial with { TrialId = Guid.Empty };
        Assert.False(late.TrialEnded(Module, [], missing, missing, false));
        Assert.False(late.TrialEnded(Module, [], trial, trial with { TrialId = Guid.NewGuid() }, false));
        Assert.False(late.TrialEnded(Module, [], trial, trial with { EndsAtUtc = DueUtc }, false));
        Assert.False(late.TrialEnded(Module, [], trial, trial, true));
        Assert.False(late.TrialEnded(Module, [manual], trial, trial, false));
        Assert.False(late.TrialEnded(Module, [manual with { EndedAtUtc = EndUtc.AddHours(1), Enabled = false }], trial, trial, false));
        Assert.False(late.TrialEnded(Module with { DefaultEnabled = true }, [], trial, trial, false));
    }

    [Fact]
    public void Price_requires_the_pending_contract_and_its_exact_terms_even_after_the_cutoff()
    {
        var price = Price;
        var amount = price.Amount;
        var second = price with { SubscriptionId = Guid.NewGuid() };
        var due = ForManager(DueUtc);
        Assert.False(ForManager(DueUtc.AddTicks(-1)).PriceChanging(price, price));
        Assert.True(due.PriceChanging(price, price with { Amount = new Money(10.25m, amount.Currency) }));
        Assert.True(ForManager(EndUtc.AddDays(1)).PriceChanging(second, second));
        Assert.False(due.PriceChanging(price, null));
        Assert.False(due.PriceChanging(price, second));
        Assert.False(due.PriceChanging(price, price with { PriceId = Guid.NewGuid() }));
        Assert.False(due.PriceChanging(price, price with { Amount = new Money(10.26m, amount.Currency) }));
        Assert.False(due.PriceChanging(price, price with { Amount = new Money(10.25m, CurrencyCode.Create("USD").Value) }));
        Assert.False(due.PriceChanging(price, price with { StartsAtUtc = EndUtc.AddTicks(1) }));
    }

    [Fact]
    public void A_resumed_batch_considers_only_pending_contracts_even_for_the_same_manager()
    {
        var manager = ForManager(DueUtc);
        var contracts = Enumerable.Range(0, 400).Select(_ => Price with { SubscriptionId = Guid.NewGuid() }).ToArray();
        var pending = contracts.Skip(100).ToHashSet();
        var eligible = contracts.Where(contract => manager.PriceChanging(contract,
            pending.Contains(contract) ? contract : null));

        Assert.Equal(contracts.Skip(100), eligible);
        var missing = Price with { SubscriptionId = Guid.Empty };
        Assert.False(manager.PriceChanging(missing, missing));
    }

    [Theory]
    [InlineData(TenantStatus.Suspended, MemberStatus.Active, Permissions.Modules.Manage)]
    [InlineData(TenantStatus.Closed, MemberStatus.Active, Permissions.Modules.Manage)]
    [InlineData(TenantStatus.Active, MemberStatus.Removed, Permissions.Modules.Manage)]
    [InlineData(TenantStatus.Active, MemberStatus.Inactive, Permissions.Modules.Manage)]
    [InlineData(TenantStatus.Active, MemberStatus.Active, Permissions.Modules.Read)]
    public void No_notice_survives_losing_the_audience(TenantStatus tenant, MemberStatus member, string permission)
    {
        var trial = Trial;
        var price = Price;
        var policy = new ModuleNoticePolicy(tenant, member, [permission], EndUtc);
        Assert.False(policy.TrialEnded(Module, [], trial, trial, false));
        Assert.Null(policy.AccessEnded(Module, [Grant], EndUtc));
        Assert.False(policy.PriceChanging(price, price));
        Assert.False(new ModuleNoticePolicy(tenant, member, [permission], DueUtc).AccessEnding(Module, [Grant], LastDay, DueUtc));
    }

    private static ModuleNoticePolicy ForManager(DateTime nowUtc) =>
        new(TenantStatus.Active, MemberStatus.Active, [Permissions.Modules.Manage], nowUtc);
}

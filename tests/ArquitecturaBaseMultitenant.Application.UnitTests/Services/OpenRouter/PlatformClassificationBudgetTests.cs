using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Settings;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>La clasificación del alta solo usa la cuenta y el presupuesto dedicados de Plataforma.</summary>
public sealed class PlatformClassificationBudgetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Even_an_authorized_organization_cannot_finance_classification(bool ownKey)
    {
        var scene = new PlatformOpenRouterConnectionResolverTests.Fixture(business: true, own: ownKey);
        var request = scene.Scope.Allowed with
        {
            Purpose = PlatformClassificationAuthorization.Purpose,
            Classification = new(scene.Scope.Actor.OrganizationId!.Value, Guid.CreateVersion7(), Guid.CreateVersion7(), Usd(1), Usd(1)),
        };
        Assert.True(OpenRouterUsagePolicy.Resolve(request, scene.Scope with { Allowed = request }).IsFailure);
        Assert.True(OpenRouterUsagePolicy.Resolve(scene.Scope.Allowed, scene.Scope).IsSuccess);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("zero")]
    [InlineData("changed")]
    [InlineData("shared")]
    [InlineData("attempt")]
    [InlineData("request")]
    public async Task A_generic_platform_balance_never_substitutes_for_the_authorized_budget(string reason)
    {
        var scene = new PlatformOpenRouterConnectionResolverTests.Fixture();
        using var store = new OpenRouterUsageLedgerDouble(scene.Scope);
        var a = store.Attempt;
        var grant = new PlatformClassificationAuthorization(Guid.CreateVersion7(), a.OperationId, a.AttemptId, Usd(1), Usd(1));
        grant = reason switch
        {
            "missing" => grant with { MonthlyClassificationBudget = null },
            "zero" => grant with { MonthlyClassificationBudget = Usd(0) },
            "changed" => grant with { MonthlyClassificationBudget = Usd(2) },
            "attempt" => grant with { AuthorizationId = Guid.CreateVersion7() },
            "request" => grant with { RequestId = Guid.CreateVersion7() },
            _ => grant,
        };
        var request = a.Binding.Request with { Purpose = PlatformClassificationAuthorization.Purpose, Classification = grant };
        var attempt = a with { Binding = a.Binding with { Request = request } };
        store.Scope = store.Scope with { Allowed = request };
        store.Quote = store.Quote with { Binding = attempt.Binding };
        var day = new OpenRouterUsageDay(DateOnly.FromDateTime(store.Clock.GetUtcNow().UtcDateTime), Usd(1), Usd(0), Usd(0));
        store.Budget = store.Budget with { MonthUtc = day.MonthUtc, Daily = day };
        if (reason != "shared") store.Budget = store.Budget with { Purpose = PlatformClassificationAuthorization.Purpose };
        Assert.True((await store.Replica().ReserveAsync(attempt, Ct)).IsFailure);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Requests_from_two_organizations_compete_for_the_last_platform_unit_and_cannot_replay()
    {
        using var bank = new Bank();
        var store = bank.Store;
        var requests = new[] { bank.Add(), bank.Add() };
        var results = await Task.WhenAll(requests.Select(r =>
            bank.Replica().TryClaimAsync(r.OrganizationId, r.RequestId, r.AuthorizationId, Ct)));
        var winner = requests[Assert.Single(Enumerable.Range(0, 2), i => results[i] is not null)];
        var permit = Assert.Single(results, result => result is not null)!;
        Assert.True(await permit.TryBeginSendAsync(Ct));
        var entry = store.Stored(winner.RequestId);
        Assert.Equal(new OpenRouterUsageAccount(null, OpenRouterOwner.Platform), entry.Attempt.Binding.Account);
        Assert.Equal(PlatformOpenRouterConnection.SingletonId, entry.Attempt.Binding.ConnectionId);
        Assert.Equal(winner.AuthorizationId, entry.Reservation.ClaimedAttemptId);
        Assert.Equal(Usd(1), store.Budget.Held);
        Assert.Equal(Usd(0), store.Budget.Spent);
        Assert.Equal(1, bank.Platform.Openings);
        Assert.Equal(2, store.Writes);

        var another = bank.Replica();
        Assert.Null(await another.TryClaimAsync(winner.OrganizationId, winner.RequestId, winner.AuthorizationId, Ct));
        Assert.Null(await another.TryClaimAsync(winner.OrganizationId, winner.RequestId, Guid.CreateVersion7(), Ct));
        store.Scope = store.Scope with { Limits = store.Scope.Limits! with { BudgetAvailable = false, DailyQuotaAvailable = false } };
        Assert.True(await another.CanDeliverAsync(winner.OrganizationId, winner.RequestId, winner.AuthorizationId, permit, Ct));
        Assert.False(await another.CanDeliverAsync(Guid.CreateVersion7(), winner.RequestId, winner.AuthorizationId, permit, Ct));
        store.Receipt = new(entry.Attempt, "only-charge", Usd(0.65m));
        Assert.True((await store.Replica().ReconcileAsync(entry.Attempt, Ct)).IsSuccess);
        Assert.Equal(Usd(0.65m), store.Budget.Spent);
        Assert.Equal(Usd(0), store.Budget.Held);
        Assert.True(await another.CanDeliverAsync(winner.OrganizationId, winner.RequestId, winner.AuthorizationId, permit, Ct));
        store.Scope = store.Scope with { OperationAllowed = false };
        Assert.False(await another.CanDeliverAsync(winner.OrganizationId, winner.RequestId, winner.AuthorizationId, permit, Ct));
        Assert.Equal(3, store.Writes);
    }

    [Theory]
    [InlineData("spent")]
    [InlineData("absent")]
    [InlineData("revoked")]
    [InlineData("wrong-owner")]
    [InlineData("other-organization")]
    public async Task No_fallback_or_opening_when_the_platform_budget_cannot_cover_the_request(string reason)
    {
        using var bank = new Bank();
        var store = bank.Store;
        var grant = bank.Add();
        var binding = store.Operations[grant.RequestId];
        switch (reason)
        {
            case "spent": store.Budget = store.Budget with { Spent = Usd(0.01m) }; break;
            case "absent": store.CanReadLedger = false; break;
            case "revoked": store.OnLock = () => store.Scope = store.Scope with { OperationAllowed = false }; break;
            case "wrong-owner":
                store.Operations[grant.RequestId] = binding with { Account = new(grant.OrganizationId, OpenRouterOwner.Organization) };
                break;
            case "other-organization": grant = grant with { OrganizationId = Guid.CreateVersion7() }; break;
        }
        Assert.Null(await bank.Replica().TryClaimAsync(grant.OrganizationId, grant.RequestId, grant.AuthorizationId, Ct));
        Assert.Equal(0, bank.Platform.RepositoryReads);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Same_request_can_win_only_once_even_when_the_budget_covers_two_attempts()
    {
        using var bank = new Bank();
        var store = bank.Store;
        store.Budget = store.Budget with { Limit = Usd(2), Daily = store.Budget.Daily! with { Limit = Usd(2) } };
        var r = bank.Add();
        var results = await Task.WhenAll(bank.Replica().TryClaimAsync(r.OrganizationId, r.RequestId, r.AuthorizationId, Ct),
            bank.Replica().TryClaimAsync(r.OrganizationId, r.RequestId, r.AuthorizationId, Ct));
        var permit = Assert.Single(results, allowed => allowed is not null)!;
        Assert.True(await permit.TryBeginSendAsync(Ct));
        var next = r with { AuthorizationId = Guid.CreateVersion7() };
        var binding = store.Operations[r.RequestId];
        store.Operations[r.RequestId] = binding with { Request = binding.Request with { Classification = next } };
        Assert.Null(await bank.Replica().TryClaimAsync(next.OrganizationId, next.RequestId, next.AuthorizationId, Ct));
        Assert.False(await bank.Replica().CanDeliverAsync(next.OrganizationId, next.RequestId, next.AuthorizationId, permit, Ct));
        Assert.Equal(Usd(1), store.Budget.Held);
        Assert.Equal(2, store.Writes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task No_organization_balance_can_be_used_even_with_the_same_limit(bool ownKey)
    {
        using var bank = new Bank();
        var grant = bank.Add();
        var store = bank.Store;
        var other = store.Budget with { Account = new(grant.OrganizationId, ownKey ? OpenRouterOwner.Organization : OpenRouterOwner.Platform) };
        store.Budget = other;
        Assert.Null(await bank.Replica().TryClaimAsync(grant.OrganizationId, grant.RequestId, grant.AuthorizationId, Ct));
        Assert.Same(other, store.Budget);
        Assert.Equal(0, store.Writes);
        Assert.Equal(0, bank.Platform.Openings);
    }

    [Fact]
    public async Task Lowering_the_ceiling_while_opening_prevents_claim_and_keeps_the_original_hold()
    {
        using var bank = new Bank();
        var store = bank.Store;
        var grant = bank.Add();
        bank.Platform.DuringOpen = () => store.Budget = store.Budget with { Limit = Usd(0.10m) };
        Assert.Null(await bank.Replica().TryClaimAsync(grant.OrganizationId, grant.RequestId, grant.AuthorizationId, Ct));
        Assert.Equal(1, bank.Platform.Openings);
        Assert.Equal(1, store.Writes);
        Assert.Null(store.Stored(grant.RequestId).Reservation.ClaimedAttemptId);
        Assert.False(await bank.Replica().CanDeliverAsync(grant.OrganizationId, grant.RequestId, grant.AuthorizationId,
            new(_ => Task.FromResult(true)), Ct));
    }

    internal sealed class Bank : IPlatformClassificationReader, IDisposable
    {
        internal PlatformOpenRouterConnectionResolverTests.Fixture Platform { get; } = new();
        internal OpenRouterUsageLedgerDouble Store { get; }

        internal Bank()
        {
            Store = new(Platform.Scope);
            var day = new OpenRouterUsageDay(DateOnly.FromDateTime(Store.Clock.GetUtcNow().UtcDateTime),
                Usd(1), Usd(0), Usd(0));
            Store.Budget = Store.Budget with
            {
                Purpose = PlatformClassificationAuthorization.Purpose,
                MonthUtc = day.MonthUtc,
                Daily = day,
            };
        }

        internal PlatformClassificationAuthorization Add()
        {
            var grant = new PlatformClassificationAuthorization(Guid.CreateVersion7(), Guid.CreateVersion7(),
                Guid.CreateVersion7(), Store.Budget.Limit, Store.Budget.Daily?.Limit);
            var request = Platform.Scope.Allowed with { Purpose = PlatformClassificationAuthorization.Purpose, Classification = grant };
            Store.Operations.Add(grant.RequestId, OpenRouterUsagePolicy.Resolve(request, Platform.Scope with { Allowed = request }).Value);
            return grant;
        }

        public Task<PlatformClassificationRow?> FindAsync(Guid organizationId, Guid requestId, CancellationToken ct) =>
            Task.FromResult(Store.Operations.TryGetValue(requestId, out var binding)
                ? new PlatformClassificationRow(binding) : null);

        internal PlatformClassificationBudgetGuard Replica()
        {
            var usage = Store.Replica();
            return new(this, usage, new(Platform, usage, Platform, new(Store.Clock)), new(usage, Store.Clock));
        }

        public void Dispose() => Store.Dispose();
    }
}

using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Pruebas de B6 sin red ni registro del Asistente. El repositorio simula exclusión entre réplicas.</summary>
public sealed class OpenRouterUsageServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_replicas_compete_for_the_last_unit_and_only_one_claim_can_send()
    {
        using var store = new OpenRouterUsageLedgerDouble();
        var replicas = new[] { store.Replica(), store.Replica() };
        var attempts = Enumerable.Range(0, 1000).Select(_ =>
            new OpenRouterUsageAttempt(Guid.CreateVersion7(), Guid.CreateVersion7(), store.Attempt.Binding)).ToArray();
        var results = await Task.WhenAll(attempts.Select((a, i) => replicas[i % 2].ReserveAsync(a, Ct)));
        var winner = attempts[Assert.Single(Enumerable.Range(0, results.Length), i => results[i].IsSuccess)];
        Assert.Equal(Usd(1), store.Budget.Held);
        Assert.Equal(1, store.Writes);

        store.Scope = store.Scope with { Limits = store.Scope.Limits! with { DailyQuotaAvailable = false, BudgetAvailable = false } };
        var claims = await Task.WhenAll(replicas.Select(r => r.ClaimAsync(winner, store.Scope.Connection!, Ct)));
        Assert.Single(claims, result => result.IsSuccess);
        Assert.Equal(2, store.Writes);
    }

    [Theory]
    [InlineData("budget")]
    [InlineData("daily")]
    [InlineData("access")]
    [InlineData("identity")]
    [InlineData("window")]
    [InlineData("currency")]
    [InlineData("pending")]
    [InlineData("unknown")]
    [InlineData("expired")]
    public async Task Missing_authority_or_invalid_maximum_denies_the_reservation(string change)
    {
        using var store = new OpenRouterUsageLedgerDouble();
        var limits = store.Scope.Limits!;
        switch (change)
        {
            case "budget": store.Budget = store.Budget with { Limit = Usd(0) }; break;
            case "daily": store.Scope = store.Scope with { Limits = limits with { DailyQuotaAvailable = false } }; break;
            case "access": store.Scope = store.Scope with { OperationAllowed = false }; break;
            case "identity": store.Budget = store.Budget with { Account = new(Guid.CreateVersion7(), OpenRouterOwner.Platform) }; break;
            case "window": store.Quote = store.Quote with { WindowId = Guid.CreateVersion7() }; break;
            case "currency": store.Quote = store.Quote with { Maximum = new Money(1, CurrencyCode.Create("EUR").Value) }; break;
            case "pending": store.Budget = store.Budget with { Held = Usd(0.01m) }; break;
            case "unknown": store.CanReadLedger = false; break;
            case "expired": store.OnLock = () => store.Clock.Advance(TimeSpan.FromMinutes(1)); break;
        }
        Assert.True((await store.Replica().ReserveAsync(store.Attempt, Ct)).IsFailure);
        Assert.Equal(0, store.Writes);
    }

    [Theory]
    [InlineData("scope")]
    [InlineData("opened")]
    [InlineData("rate")]
    [InlineData("attempt")]
    [InlineData("expired")]
    public async Task Authorization_and_exact_opening_are_checked_again_under_lock(string change)
    {
        using var store = new OpenRouterUsageLedgerDouble(own: true);
        var service = store.Replica();
        var opened = store.Scope.Connection!;
        var attempt = store.Attempt;
        Assert.True((await service.ReserveAsync(attempt, Ct)).IsSuccess);
        Assert.True((await service.ReserveAsync(attempt, Ct)).IsSuccess);
        switch (change)
        {
            case "scope": store.OnLock = () => store.Scope = store.Scope with { OwnerAllowed = false }; break;
            case "opened": opened = opened with { Version = 2 }; break;
            case "rate": store.Quote = store.Quote with { TariffId = Guid.CreateVersion7() }; break;
            case "attempt": attempt = attempt with { AttemptId = Guid.CreateVersion7() }; break;
            case "expired": store.OnLock = () => store.Clock.Advance(TimeSpan.FromMinutes(1)); break;
        }
        Assert.True((await service.ClaimAsync(attempt, opened, Ct)).IsFailure);
        Assert.Null(store.Entry.Reservation.ClaimedAttemptId);
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public async Task Only_an_unclaimed_expired_reservation_can_be_returned_without_a_receipt()
    {
        using var store = new OpenRouterUsageLedgerDouble();
        var service = store.Replica();
        var a = store.Attempt;
        Assert.True((await service.ReserveAsync(a, Ct)).IsSuccess);
        Assert.True((await service.ReconcileAsync(a, Ct)).IsFailure);
        store.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await service.ReconcileAsync(a, Ct)).IsSuccess);
        Assert.True((await service.ReconcileAsync(a, Ct)).IsSuccess);
        Assert.Equal(Usd(0), store.Budget.Held);
        Assert.Equal(Usd(0), store.Budget.Spent);
        Assert.Equal(2, store.Writes);
        Assert.True((await service.ClaimAsync(a, store.Scope.Connection!, Ct)).IsFailure);
        Assert.True((await service.ReserveAsync(a, Ct)).IsFailure);
    }

    [Fact]
    public async Task An_uncertain_call_is_not_replayed_and_settles_once_against_the_original_account_after_rotation()
    {
        using var store = new OpenRouterUsageLedgerDouble(own: true);
        var first = store.Replica();
        var second = store.Replica();
        var a = store.Attempt;
        var connection = store.Scope.Connection!;
        Assert.True((await first.ReserveAsync(a, Ct)).IsSuccess);
        Assert.True((await first.ClaimAsync(a, connection, Ct)).IsSuccess);
        Assert.True((await second.ReconcileAsync(a, Ct)).IsFailure);
        Assert.True((await second.ClaimAsync(a, connection, Ct)).IsFailure);
        Assert.True((await second.ReserveAsync(a with { OperationId = Guid.CreateVersion7() }, Ct)).IsFailure);
        Assert.Equal(Usd(1), store.Budget.Held);
        store.Scope = store.Scope with { OperationAllowed = false, Connection = connection with { Version = 2 } };
        store.Clock.Advance(TimeSpan.FromDays(1));
        Assert.True((await second.ReconcileAsync(a, Ct)).IsFailure);
        Assert.Equal(Usd(1), store.Budget.Held);
        store.Receipt = new(a, "receipt-1", Usd(0.35m));
        var settled = await Task.WhenAll(first.ReconcileAsync(a, Ct), second.ReconcileAsync(a, Ct));
        Assert.All(settled, r => Assert.True(r.IsSuccess));
        Assert.Equal(a.Binding, store.Entry.Reservation.Binding);
        Assert.Equal(a.Binding.Account, store.Budget.Account);
        Assert.Equal(Usd(0), store.Budget.Held);
        Assert.Equal(Usd(0.35m), store.Budget.Spent);
        store.Receipt = store.Receipt with { Amount = Usd(0.20m) };
        Assert.True((await second.ReconcileAsync(a, Ct)).IsFailure);
        Assert.Equal(3, store.Writes);
    }

    [Fact]
    public async Task Only_verified_matching_receipts_release_the_hold_and_a_reference_cannot_pay_twice()
    {
        using var store = new OpenRouterUsageLedgerDouble();
        var service = store.Replica();
        var a = store.Attempt;
        var b = a with { OperationId = Guid.CreateVersion7(), AttemptId = Guid.CreateVersion7() };
        var opened = store.Scope.Connection!;
        store.Receipt = new(a, "same-reference", Usd(0));
        Assert.True((await service.ReserveAsync(a, Ct)).IsSuccess);
        Assert.True((await service.ReconcileAsync(a, Ct)).IsFailure);
        Assert.True((await service.ClaimAsync(a, opened, Ct)).IsSuccess);
        Assert.True((await service.ReconcileAsync(a, Ct)).IsSuccess);
        Assert.True((await service.ReserveAsync(b, Ct)).IsSuccess);
        Assert.True((await service.ClaimAsync(b, opened, Ct)).IsSuccess);
        store.Receipt = new(b, "same-reference", Usd(1));
        Assert.True((await service.ReconcileAsync(b, Ct)).IsFailure);
        store.Receipt = new(a, "different", Usd(1));
        Assert.True((await service.ReconcileAsync(b, Ct)).IsFailure);
        store.Receipt = new(b, "different", new Money(1, CurrencyCode.Create("EUR").Value));
        Assert.True((await service.ReconcileAsync(b, Ct)).IsFailure);
        store.Receipt = new(b, "different", Usd(1));
        store.CanReadLedger = false;
        Assert.True((await service.ReconcileAsync(b, Ct)).IsFailure);
        Assert.Equal(Usd(1), store.Budget.Held);
        Assert.Equal(Usd(0), store.Budget.Spent);
    }
}

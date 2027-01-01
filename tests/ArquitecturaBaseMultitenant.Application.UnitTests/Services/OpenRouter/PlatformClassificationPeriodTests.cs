using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Dos límites simultáneos en UTC. Una sola operación con su fecha de reserva original.</summary>
public sealed class PlatformClassificationPeriodTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("day")]
    [InlineData("month")]
    [InlineData("both")]
    [InlineData("currency")]
    [InlineData("missing-day")]
    [InlineData("missing-month")]
    [InlineData("missing-row")]
    [InlineData("stale-day")]
    [InlineData("stale-month")]
    public async Task Both_current_counters_must_cover_the_same_maximum(string reason)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var store = bank.Store;
        var grant = bank.Add();
        var budget = store.Budget;
        var day = budget.Daily!;
        switch (reason)
        {
            case "day": store.Budget = budget with { Daily = day with { Spent = Usd(0.01m) } }; break;
            case "month": store.Budget = budget with { Held = Usd(0.01m) }; break;
            case "both": store.Budget = budget with { Held = Usd(0.01m), Daily = day with { Held = Usd(0.01m) } }; break;
            case "currency":
                var eur = new Money(0, CurrencyCode.Create("EUR").Value);
                store.Budget = budget with { Daily = day with { Held = eur } };
                break;
            case "missing-day":
            case "missing-month":
                var changed = reason == "missing-day" ? grant with { DailyClassificationBudget = null }
                    : grant with { MonthlyClassificationBudget = null };
                var binding = store.Operations[grant.RequestId];
                store.Operations[grant.RequestId] = binding with { Request = binding.Request with { Classification = changed } };
                break;
            case "missing-row": store.Budget = budget with { Daily = null }; break;
            case "stale-day": store.Clock.Advance(TimeSpan.FromDays(1)); break;
            case "stale-month": store.Budget = budget with { MonthUtc = day.MonthUtc.AddMonths(-1) }; break;
        }
        Assert.Null(await bank.Replica().TryClaimAsync(grant.OrganizationId, grant.RequestId, grant.AuthorizationId, Ct));
        Assert.Equal(0, store.Writes);
        Assert.Equal(0, bank.Platform.Openings);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(1, 1)]
    public async Task The_tighter_limit_wins_between_replicas(int daily, int monthly)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var store = bank.Store;
        store.Budget = store.Budget with { Limit = Usd(monthly), Daily = store.Budget.Daily! with { Limit = Usd(daily) } };
        var pair = new[] { bank.Add(), bank.Add() };
        var results = await Task.WhenAll(pair.Select(r =>
            bank.Replica().TryClaimAsync(r.OrganizationId, r.RequestId, r.AuthorizationId, Ct)));
        var winner = pair[Assert.Single(Enumerable.Range(0, 2), i => results[i] is not null)];
        Assert.Equal(Usd(1), store.Budget.Held);
        Assert.Equal(Usd(1), store.Budget.Daily!.Held);
        Assert.Null(await bank.Replica().TryClaimAsync(winner.OrganizationId, winner.RequestId, winner.AuthorizationId, Ct));
        var attempt = store.Stored(winner.RequestId).Attempt;
        store.Receipt = new(attempt, "final", Usd(0.25m));
        Assert.True((await store.Replica().ReconcileAsync(attempt, Ct)).IsSuccess);
        Assert.True((await store.Replica().ReconcileAsync(attempt, Ct)).IsSuccess);
        Assert.Equal(Usd(0.25m), store.Budget.Spent);
        Assert.Equal(Usd(0.25m), store.Budget.Daily.Spent);
        Assert.Equal(Usd(0), store.Budget.Daily.Held);
        Assert.Equal(3, store.Writes);
    }

    [Fact]
    public async Task A_new_day_keeps_monthly_usage_and_a_late_charge_stays_in_the_original_month()
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var store = bank.Store;
        store.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 30, 23, 59, 59, TimeSpan.Zero));
        store.Budget = store.Budget with { Limit = Usd(2) };
        var calendar = new Calendar(store);
        var first = bank.Add();
        Assert.NotNull(await bank.Replica().TryClaimAsync(first.OrganizationId, first.RequestId, first.AuthorizationId, Ct));
        var blocked = bank.Add();
        Assert.Null(await bank.Replica().TryClaimAsync(blocked.OrganizationId, blocked.RequestId, blocked.AuthorizationId, Ct));

        store.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = bank.Add();
        Assert.NotNull(await bank.Replica().TryClaimAsync(second.OrganizationId, second.RequestId, second.AuthorizationId, Ct));
        Assert.Equal(Usd(2), store.Budget.Held);
        Assert.Equal(Usd(1), store.Budget.Daily!.Held);
        var old = store.Stored(first.RequestId).Attempt;
        store.Receipt = new(old, "first", Usd(1));
        Assert.True((await store.Replica().ReconcileAsync(old, Ct)).IsSuccess);
        Assert.Equal(Usd(1), calendar.Days[new(2026, 12, 30)].Spent);

        store.Clock.Advance(TimeSpan.FromDays(1));
        var third = bank.Add();
        Assert.NotNull(await bank.Replica().TryClaimAsync(third.OrganizationId, third.RequestId, third.AuthorizationId, Ct));
        var late = store.Stored(second.RequestId).Attempt;
        store.Receipt = new(late, "late", Usd(0.5m));
        Assert.True((await store.Replica().ReconcileAsync(late, Ct)).IsSuccess);
        Assert.Equal(Usd(1.5m), calendar.Months[new(2026, 12, 1)].Spent);
        Assert.Equal(Usd(0.5m), calendar.Days[new(2026, 12, 31)].Spent);
        Assert.Equal(Usd(1), calendar.Months[new(2027, 1, 1)].Held);
        Assert.Equal(Usd(0), calendar.Months[new(2027, 1, 1)].Spent);
        Assert.Null(await bank.Replica().TryClaimAsync(second.OrganizationId, second.RequestId, second.AuthorizationId, Ct));
    }

    [Fact]
    public async Task A_fully_spent_month_blocks_the_next_day_even_with_a_fresh_daily_limit()
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var store = bank.Store;
        store.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 30, 23, 59, 59, TimeSpan.Zero));
        var calendar = new Calendar(store);
        var first = bank.Add();
        Assert.NotNull(await bank.Replica().TryClaimAsync(first.OrganizationId, first.RequestId, first.AuthorizationId, Ct));
        var attempt = store.Stored(first.RequestId).Attempt;
        store.Receipt = new(attempt, "spent", Usd(1));
        Assert.True((await store.Replica().ReconcileAsync(attempt, Ct)).IsSuccess);

        store.Clock.Advance(TimeSpan.FromSeconds(1));
        var next = bank.Add();
        Assert.Null(await bank.Replica().TryClaimAsync(next.OrganizationId, next.RequestId, next.AuthorizationId, Ct));
        Assert.Equal(Usd(1), calendar.Months[new(2026, 12, 1)].Spent);
        Assert.Single(calendar.Days);
        Assert.Equal(1, bank.Platform.Openings);
        Assert.Equal(3, store.Writes);
    }

    private sealed class Calendar
    {
        internal Dictionary<DateOnly, OpenRouterUsageBudget> Months { get; } = [];
        internal Dictionary<DateOnly, OpenRouterUsageDay> Days { get; } = [];

        public Calendar(OpenRouterUsageLedgerDouble store)
        {
            var initial = store.Budget;
            store.LoadPeriod = entry =>
            {
                var date = entry?.Quote.DayUtc ?? DateOnly.FromDateTime(store.Clock.GetUtcNow().UtcDateTime);
                var day = Days.GetValueOrDefault(date) ?? initial.Daily! with { DayUtc = date };
                var budget = Months.GetValueOrDefault(day.MonthUtc)
                    ?? initial with { WindowId = Guid.CreateVersion7(), MonthUtc = day.MonthUtc };
                return budget with { Daily = day };
            };
            store.SavePeriod = budget =>
            {
                Months[budget.MonthUtc!.Value] = budget;
                Days[budget.Daily!.DayUtc] = budget.Daily;
            };
        }
    }
}

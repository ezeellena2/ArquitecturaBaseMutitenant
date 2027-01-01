using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Ejercita las lecturas locales de tarifa y comprobante en la reserva, la toma y la conciliación.</summary>
public sealed class OpenRouterBillingReadingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("revoked")]
    [InlineData("future")]
    [InlineData("end")]
    [InlineData("local")]
    [InlineData("attempt")]
    [InlineData("precision")]
    public async Task A_maximum_alone_cannot_authorize_a_reservation(string reason)
    {
        using var store = new OpenRouterUsageLedgerDouble();
        var now = store.Clock.GetUtcNow().UtcDateTime;
        store.ReadTariff = reading => reason switch
        {
            "revoked" => reading with { Authorized = false },
            "future" => reading with { FromUtc = now.AddTicks(1) },
            "end" => reading with { UntilUtc = now },
            "local" => reading with { FromUtc = DateTime.SpecifyKind(now, DateTimeKind.Unspecified) },
            "attempt" => reading with { AttemptId = Guid.CreateVersion7() },
            "precision" => reading with { Quote = reading.Quote with { Maximum = Usd(0.0000000000001m) } },
            _ => throw new ArgumentOutOfRangeException(nameof(reason)),
        };

        Assert.True((await store.Replica().ReserveAsync(store.Attempt, Ct)).IsFailure);
        Assert.Equal(0, store.Writes);
        Assert.Equal(Usd(0), store.Budget.Held);
    }

    [Fact]
    public async Task Losing_tariff_authority_after_opening_stops_claim_and_does_not_prevent_release()
    {
        using var store = new OpenRouterUsageLedgerDouble(own: true);
        var service = store.Replica();
        var guard = new OpenRouterReservedUsageGuard(service, store.Clock);
        var attempt = store.Attempt;
        var now = store.Clock.GetUtcNow().UtcDateTime;
        store.ReadTariff = reading => reading with { FromUtc = now, UntilUtc = now.AddSeconds(1) };
        Assert.True((await service.ReserveAsync(attempt, Ct)).IsSuccess);
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Dispatch, Ct)).IsSuccess);

        store.OnLock = () => store.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await service.ClaimAsync(attempt, store.Scope.Connection!, Ct)).IsFailure);
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Dispatch, Ct)).IsFailure);
        Assert.True((await service.ReserveAsync(attempt, Ct)).IsFailure);
        Assert.Null(store.Entry.Reservation.ClaimedAttemptId);
        Assert.Equal(Usd(1), store.Budget.Held);
        store.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await service.ReconcileAsync(attempt, Ct)).IsSuccess);
        Assert.Equal(Usd(0), store.Budget.Held);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Each_delivery_needs_current_tariff_authority_even_when_the_charge_is_final(bool settled)
    {
        using var store = new OpenRouterUsageLedgerDouble();
        var service = store.Replica();
        var attempt = store.Attempt;
        var guard = new OpenRouterReservedUsageGuard(store.Replica(), store.Clock);
        Assert.True((await service.ReserveAsync(attempt, Ct)).IsSuccess);
        Assert.True((await service.ClaimAsync(attempt, store.Scope.Connection!, Ct)).IsSuccess);
        if (settled)
        {
            store.Receipt = new(attempt, "test-charge", Usd(0.1m));
            Assert.True((await service.ReconcileAsync(attempt, Ct)).IsSuccess);
        }

        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsSuccess);
        store.ReadTariff = reading => reading with { Authorized = false };
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsFailure);
        store.ReadTariff = _ => null;
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsFailure);
        Assert.Equal(settled ? 3 : 2, store.Writes);
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("provisional")]
    [InlineData("turn")]
    [InlineData("window")]
    [InlineData("tariff")]
    [InlineData("account")]
    [InlineData("rotation")]
    [InlineData("precision")]
    public async Task Incomplete_or_unrelated_evidence_keeps_the_original_hold_until_verified(string reason)
    {
        using var store = new OpenRouterUsageLedgerDouble(own: true);
        var service = store.Replica();
        var attempt = store.Attempt;
        var quote = store.Quote;
        Assert.True((await service.ReserveAsync(attempt, Ct)).IsSuccess);
        Assert.True((await service.ClaimAsync(attempt, store.Scope.Connection!, Ct)).IsSuccess);
        store.Receipt = new(attempt, "verified-reference", Usd(0.000000000001m));
        store.ReadReceipt = reading => reason switch
        {
            "revoked" => reading with { Authorized = false },
            "provisional" => reading with { Final = false },
            "turn" => reading with { Quote = quote with { TurnId = Guid.CreateVersion7() } },
            "window" => reading with { Quote = quote with { WindowId = Guid.CreateVersion7() } },
            "tariff" => reading with { Quote = quote with { TariffId = Guid.CreateVersion7() } },
            "account" => reading with
            {
                Quote = quote with { Binding = quote.Binding with { Account = new(Guid.CreateVersion7(), OpenRouterOwner.Organization) } },
            },
            "rotation" => reading with { Quote = quote with { Binding = quote.Binding with { ConnectionVersion = 2 } } },
            "precision" => reading with { Receipt = reading.Receipt with { Amount = Usd(0.0000000000001m) } },
            _ => throw new ArgumentOutOfRangeException(nameof(reason)),
        };

        Assert.True((await service.ReconcileAsync(attempt, Ct)).IsFailure);
        Assert.Equal(Usd(1), store.Budget.Held);
        Assert.Equal(Usd(0), store.Budget.Spent);
        Assert.Null(store.Entry.Receipt);

        store.ReadReceipt = reading => reading;
        store.ReadTariff = _ => null;
        store.Scope = store.Scope with { OperationAllowed = false };
        Assert.True((await store.Replica().ReconcileAsync(attempt, Ct)).IsSuccess);
        Assert.Equal(Usd(0.000000000001m), store.Budget.Spent);
        Assert.Equal(Usd(0), store.Budget.Held);
        var guard = new OpenRouterReservedUsageGuard(service, store.Clock);
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsFailure);
        Assert.Equal(3, store.Writes);
    }
}

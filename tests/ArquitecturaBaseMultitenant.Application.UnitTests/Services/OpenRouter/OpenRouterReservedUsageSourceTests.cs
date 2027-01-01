using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Une el libro de B6 y las aperturas de B5. Solo se simulan persistencia, reloj y protección local.</summary>
public sealed class OpenRouterReservedUsageSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Platform_opens_only_the_reserved_attempt_and_delivers_the_last_unit_before_and_after_settlement()
    {
        var platform = new PlatformOpenRouterConnectionResolverTests.Fixture();
        using var store = new OpenRouterUsageLedgerDouble(platform.Scope);
        var writer = store.Replica();
        var source = Assert.IsAssignableFrom<IOpenRouterReservedUsageSource>(store.Replica());
        var resolver = new PlatformOpenRouterConnectionResolver(platform, source, platform, new(store.Clock));
        var guard = new OpenRouterReservedUsageGuard(source, store.Clock);
        var attempt = store.Attempt;
        var other = attempt with { AttemptId = Guid.CreateVersion7() };

        Assert.True((await resolver.OpenAsync(attempt, Ct)).IsFailure);
        Assert.True((await writer.ReserveAsync(attempt, Ct)).IsSuccess);
        store.Scope = store.Scope with { Limits = store.Scope.Limits! with { BudgetAvailable = false, DailyQuotaAvailable = false } };
        Assert.True((await resolver.OpenAsync(other, Ct)).IsFailure);
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsFailure);
        Assert.Equal(0, platform.RepositoryReads);

        var opened = await resolver.OpenAsync(attempt, Ct);
        Assert.True(opened.IsSuccess);
        Assert.True((await writer.ClaimAsync(attempt, opened.Value, Ct)).IsSuccess);
        Assert.True((await resolver.OpenAsync(attempt, Ct)).IsFailure);
        Assert.Equal(1, platform.Openings);
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsSuccess);
        store.Receipt = new(attempt, "sample", Usd(1));
        Assert.True((await writer.ReconcileAsync(attempt, Ct)).IsSuccess);
        Assert.Equal(Usd(0), store.Budget.Held);
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsSuccess);
        Assert.True((await guard.RevalidateAsync(other, OpenRouterUsagePhase.Delivery, Ct)).IsFailure);
        Assert.True((await resolver.OpenAsync(attempt, Ct)).IsFailure);

        store.Scope = store.Scope with { OperationAllowed = false };
        Assert.True((await guard.RevalidateAsync(attempt, OpenRouterUsagePhase.Delivery, Ct)).IsFailure);
        Assert.Equal(3, store.Writes);
    }

    [Theory]
    [InlineData("member")]
    [InlineData("rotation")]
    [InlineData("held")]
    [InlineData("tariff")]
    [InlineData("expired")]
    [InlineData("unknown")]
    public async Task Organization_rechecks_the_same_ledger_after_opening_without_claiming_or_extending(string change)
    {
        using var scene = new OrganizationOpenRouterConnectionResolverTests.Scenario();
        using var store = new OpenRouterUsageLedgerDouble(scene.Scope);
        var source = Assert.IsAssignableFrom<IOpenRouterReservedUsageSource>(store.Replica());
        var resolver = new OrganizationOpenRouterConnectionResolver(scene.Tenant, scene.Store, source, scene, new(store.Clock));
        Assert.True((await store.Replica().ReserveAsync(store.Attempt, Ct)).IsSuccess);
        scene.AfterOpen = () =>
        {
            var scope = store.Scope;
            switch (change)
            {
                case "member": store.Scope = scope with { Actor = scope.Actor with { PeriodId = Guid.CreateVersion7() } }; break;
                case "rotation": store.Scope = scope with { Connection = scope.Connection! with { Version = 2 } }; break;
                case "held": store.Budget = store.Budget with { Held = Usd(0) }; break;
                case "tariff": store.Quote = store.Quote with { TariffId = Guid.CreateVersion7() }; break;
                case "expired": store.Clock.Advance(TimeSpan.FromMinutes(1)); break;
                case "unknown": store.CanReadLedger = false; break;
            }
        };

        Assert.True((await resolver.OpenAsync(store.Attempt, Ct)).IsFailure);
        Assert.Equal([scene.Id], scene.Opened);
        Assert.Null(store.Entry.Reservation.ClaimedAttemptId);
        Assert.Equal(1, store.Writes);
    }
}

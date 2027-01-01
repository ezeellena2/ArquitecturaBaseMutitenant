using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>El origen autorizado, el intento único y la referencia contable deben pertenecer a la misma operación.</summary>
public sealed partial class PlatformClassificationPersistenceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Access_uses_the_server_binding_even_when_the_projection_returns_a_foreign_row()
    {
        using var s = new Store();
        var g = s.Grant;
        Assert.Equal(s.Attempt.Binding, (await s.Reader.FindAsync(g.OrganizationId, g.RequestId, Ct))?.Binding);
        Assert.Null(await s.Reader.FindAsync(Guid.CreateVersion7(), g.RequestId, Ct));
        Assert.Null(await s.Reader.FindAsync(g.OrganizationId, Guid.CreateVersion7(), Ct));
        var current = s.State.Ledger.Current!;
        s.State = s.State with
        {
            Ledger = s.State.Ledger with
            {
                Current = current with { Connection = current.Connection! with { Version = current.Connection!.Version + 1 } },
            }
        };
        Assert.Null(await s.Reader.FindAsync(g.OrganizationId, g.RequestId, Ct));
        s.Revoke();
        Assert.Null(await s.Reader.FindAsync(g.OrganizationId, g.RequestId, Ct));
        Assert.Empty(s.Locks);
        Assert.Empty(s.Quotas);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("purpose")]
    [InlineData("organization")]
    [InlineData("attempt")]
    public async Task A_substitute_for_the_binding_cannot_reserve_even_with_a_valid_budget(string change)
    {
        using var s = new Store();
        var binding = s.Attempt.Binding;
        var request = binding.Request;
        var replacement = change switch
        {
            "version" => binding with { ConnectionVersion = binding.ConnectionVersion + 1 },
            "purpose" => binding with { Request = request with { Purpose = "another.use" } },
            "organization" => binding with { Account = binding.Account with { OrganizationId = s.Grant.OrganizationId } },
            _ => binding with { Request = request with { Classification = s.Grant with { AuthorizationId = Guid.CreateVersion7() } } },
        };
        var proposed = s.Attempt with { Binding = replacement };
        Assert.True((await s.Usage.ReserveAsync(proposed, Ct)).IsFailure);
        Assert.Empty(s.Quotas);
        Assert.Equal(0, s.Data.Writes);
    }

    [Fact]
    public async Task Concurrent_reservations_create_a_single_hold_and_an_unindexed_attempt_cannot_be_claimed()
    {
        using var s = new Store();
        var first = s.Usage;
        var other = s.Usage;
        var a = s.Attempt;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<bool> ReserveAsync(OpenRouterUsageService service)
        {
            await ready.Task.WaitAsync(Ct);
            return (await service.ReserveAsync(a, Ct)).IsSuccess;
        }

        var both = Task.WhenAll(ReserveAsync(first), ReserveAsync(other));
        ready.SetResult();
        Assert.All(await both, success => Assert.True(success));
        Assert.Equal(PlatformClassificationQuota.Hold, Assert.Single(s.Quotas));
        s.AttemptOwner = null;
        Assert.True((await other.ClaimAsync(a, s.Data.Scope.Connection!, Ct)).IsFailure);
        Assert.Null(s.Data.Stored(a.OperationId).Reservation.ClaimedAttemptId);
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("tariff")]
    [InlineData("attempt")]
    [InlineData("limits")]
    public async Task The_last_read_under_lock_can_veto_the_hold(string reason)
    {
        using var s = new Store();
        if (reason == "attempt") s.AttemptOwner = Guid.CreateVersion7();
        s.AfterDay = () =>
        {
            var ledger = s.State.Ledger;
            s.State = s.State with
            {
                Ledger = reason switch
                {
                    "revoked" => ledger with { Current = null },
                    "tariff" => ledger with { Tariff = null },
                    _ => ledger with { Budget = ledger.Budget with { Limit = Usd(0) } },
                }
            };
        };
        Assert.True((await s.Usage.ReserveAsync(s.Attempt, Ct)).IsFailure);
        Assert.Equal(reason == "attempt" ? ["operation", "attempt"] : new[] { "operation", "attempt", "quota", "month", "day" },
            s.Locks);
        Assert.Empty(s.Quotas);
    }

    [Fact]
    public async Task The_last_unit_survives_a_replay_and_two_late_settlements_only_charge_the_original_period()
    {
        using var s = new Store();
        var a = s.Attempt;
        var g = s.Grant;
        var first = s.Usage;
        var other = s.Usage;
        Assert.True((await first.ReserveAsync(a, Ct)).IsSuccess);
        var current = s.State.Ledger.Current!;
        var empty = current with { Limits = current.Limits! with { DailyQuotaAvailable = false, BudgetAvailable = false } };
        s.State = s.State with { Ledger = s.State.Ledger with { Current = empty } };
        Assert.True((await other.ReserveAsync(a, Ct)).IsSuccess);
        Assert.Equal(a.Binding, (await s.Reader.FindAsync(g.OrganizationId, g.RequestId, Ct))?.Binding);
        Assert.True((await first.ClaimAsync(a, current.Connection!, Ct)).IsSuccess);
        Assert.NotNull(await s.Writer.ReadAsync(a, Ct));
        s.Data.Clock.Advance(TimeSpan.FromDays(40));
        s.Revoke();
        Assert.Null(await s.Writer.ReadAsync(a, Ct));
        var results = await Task.WhenAll(first.ReconcileAsync(a, Ct), other.ReconcileAsync(a, Ct));
        Assert.All(results, result => Assert.True(result.IsSuccess));
        Assert.Equal(Usd(0.25m), s.Data.Budget.Spent);
        Assert.Equal(Usd(0.25m), s.Data.Budget.Daily!.Spent);
        Assert.Equal([PlatformClassificationQuota.Hold, PlatformClassificationQuota.Unchanged,
            PlatformClassificationQuota.Unchanged], s.Quotas);
        Assert.Equal(s.Evidence!.Receipt, s.Data.Stored(a.OperationId).Receipt);
        Assert.Equal(2, s.Locks.Count(value => value == "reference"));
    }

    [Theory]
    [InlineData("taken")]
    [InlineData("changed")]
    [InlineData("revoked")]
    [InlineData("accounting")]
    public async Task The_original_hold_remains_if_the_receipt_cannot_be_verified_under_its_key(string reason)
    {
        using var s = new Store();
        var a = s.Attempt;
        Assert.True((await s.Usage.ReserveAsync(a, Ct)).IsSuccess);
        Assert.True((await s.Usage.ClaimAsync(a, s.Data.Scope.Connection!, Ct)).IsSuccess);
        s.AfterReference = () =>
        {
            if (reason == "changed") s.Evidence = s.Evidence! with { Receipt = s.Evidence!.Receipt with { Amount = Usd(0.5m) } };
            if (reason == "revoked") s.Evidence = null;
            if (reason == "accounting") s.State = s.State with { CanReconcile = false };
        };
        if (reason == "taken") s.ReferenceOwner = Guid.CreateVersion7();
        Assert.True((await s.Usage.ReconcileAsync(a, Ct)).IsFailure);
        Assert.Equal("reference", s.Locks[^1]);
        Assert.Equal(Usd(1), s.Data.Budget.Held);
        Assert.Equal(Usd(1), s.Data.Budget.Daily!.Held);
        Assert.Null(s.Data.Stored(a.OperationId).Receipt);
    }

    [Fact]
    public async Task Expiration_without_dispatch_restores_the_quota_only_once_and_disables_reads()
    {
        using var s = new Store();
        var a = s.Attempt;
        Assert.True((await s.Usage.ReserveAsync(a, Ct)).IsSuccess);
        s.Data.Clock.Advance(TimeSpan.FromMinutes(1));
        s.State = s.State with { CanReconcile = false };
        Assert.True((await s.Usage.ReconcileAsync(a, Ct)).IsFailure);
        s.State = s.State with { CanReconcile = true };
        Assert.True((await s.Usage.ReconcileAsync(a, Ct)).IsSuccess);
        Assert.True((await s.Usage.ReconcileAsync(a, Ct)).IsSuccess);
        Assert.Equal([PlatformClassificationQuota.Hold, PlatformClassificationQuota.Release], s.Quotas);
        Assert.Null(await s.Writer.ReadAsync(a, Ct));
        Assert.Null(await s.Reader.FindAsync(s.Grant.OrganizationId, s.Grant.RequestId, Ct));
    }
}

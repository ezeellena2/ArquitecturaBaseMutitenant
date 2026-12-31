using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Fixture = ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OrganizationOpenRouterConnectionFixture;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Las pruebas de una organización no habilitan otra conexión, sesión ni versión.</summary>
public sealed class OrganizationOpenRouterConnectionServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string First = "sample-first";
    private const string Next = "sample-next";

    private static async Task<SaveOpenRouterConnectionRequest> TestKeyAsync(Fixture f, string key = First)
    {
        var version = f.Current.Version;
        var test = (await f.Service.TestAsync(new(version, key), Ct)).Value;
        Assert.True(test.Success);
        Assert.NotNull(test.TestId);
        return new(version, test.TestId, "Cambio de acceso");
    }

    [Fact]
    public async Task Changing_the_issued_lifetime_invalidates_the_protected_candidate_even_before_expiry()
    {
        using var f = new Fixture { Lifetime = TimeSpan.FromMinutes(3) };
        var original = f.Current;
        var request = await TestKeyAsync(f);
        f.Lifetime = TimeSpan.FromMinutes(5);
        f.Proof = f.Proof! with { OriginalLifetime = f.Lifetime };

        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.SaveAsync(request, Ct)).Error);
        Assert.Equal(original, f.Current);
        Assert.Empty(f.Reasons);
    }

    [Fact]
    public async Task Rotation_affects_only_the_active_organization_and_replay_cannot_write_twice()
    {
        using var f = new Fixture();
        var origin = f.Actor;
        Assert.False((await f.Service.GetAsync(Ct)).Value.Configured);
        var request = await TestKeyAsync(f);
        Assert.Null(f.Current.ProtectedKey);
        var saved = (await f.Service.SaveAsync(request, Ct)).Value;
        Assert.True(saved.Configured);
        Assert.Equal(1u, saved.Version);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.SaveAsync(request, Ct)).Error);
        Assert.Single(f.Reasons);
        var firstRow = f.Current;
        f.Actor = origin with { OrganizationId = Guid.NewGuid() };
        Assert.False((await f.Service.GetAsync(Ct)).Value.Configured);
        Assert.True((await f.Service.SaveAsync(await TestKeyAsync(f, Next), Ct)).IsSuccess);
        var other = f.Current;
        f.Actor = origin;
        Assert.Equal(firstRow, f.Current);
        var replacement = await TestKeyAsync(f, "sample-third");
        Assert.Equal(firstRow, f.Current);
        Assert.True((await f.Service.SaveAsync(replacement, Ct)).IsSuccess);
        var tested = (await f.Service.TestAsync(new(f.Current.Version, null), Ct)).Value;
        Assert.True(tested.Success);
        Assert.Null(tested.TestId);
        Assert.Equal("sample-third", f.Attempts[^1]);
        Assert.Null(f.Reasons[^1]);
        f.Actor = origin with { OrganizationId = other.OrganizationId };
        Assert.Equal(other, f.Current);
    }

    [Theory]
    [InlineData("session")]
    [InlineData("user")]
    [InlineData("period")]
    [InlineData("organization")]
    [InlineData("version")]
    [InlineData("token")]
    [InlineData("payload")]
    [InlineData("future")]
    [InlineData("modified")]
    [InlineData("expiry")]
    [InlineData("provider")]
    public async Task A_proof_cannot_cross_boundaries_or_expire_while_waiting_for_the_lock(string change)
    {
        using var f = new Fixture { Expiration = null };
        if (change == "provider") f.Expiration = f.Now.AddSeconds(1);
        var save = await TestKeyAsync(f);
        switch (change)
        {
            case "session": f.Actor = f.Actor with { SessionId = Guid.NewGuid() }; break;
            case "user": f.Actor = f.Actor with { UserId = Guid.NewGuid() }; break;
            case "period": f.Actor = f.Actor with { PeriodId = Guid.NewGuid() }; break;
            case "organization": f.Actor = f.Actor with { OrganizationId = Guid.NewGuid() }; break;
            case "version": f.OnLock = () => f.Current = f.Current with { Version = 2 }; break;
            case "token": save = save with { TestId = Guid.NewGuid() }; break;
            case "payload": f.Proof = f.Proof! with { ProtectedKey = f.Protect(First, Guid.NewGuid()) }; break;
            case "future": f.Proof = f.Proof! with { TestedAtUtc = f.Now.AddMinutes(1) }; break;
            case "modified": f.Proof = f.Proof! with { TestedAtUtc = f.Now.AddSeconds(-1) }; break;
            case "expiry": f.OnLock = () => f.Advance(f.Lifetime); break;
            case "provider": f.OnLock = () => f.Advance(TimeSpan.FromSeconds(1)); break;
        }
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.SaveAsync(save, Ct)).Error);
        Assert.Empty(f.Reasons);
    }

    [Theory]
    [InlineData(3, 5, false, false)]
    [InlineData(5, 3, false, false)]
    [InlineData(3, 5, false, true)]
    [InlineData(5, 4, true, false)]
    public async Task Saving_checks_the_earliest_deadline_after_acquiring_the_lock(
        int issuedMinutes, int readerMinutes, bool providerExpires, bool justBefore)
    {
        using var f = new Fixture { Lifetime = TimeSpan.FromMinutes(issuedMinutes) };
        var original = f.Current;
        var deadline = f.Now.AddMinutes(3);
        if (providerExpires) f.Expiration = deadline;
        var request = await TestKeyAsync(f);
        f.Lifetime = TimeSpan.FromMinutes(readerMinutes);
        f.Advance(TimeSpan.FromSeconds(179));
        f.OnLock = () => f.Advance(TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(justBefore ? 1 : 0));

        var result = await f.Service.SaveAsync(request, Ct);
        Assert.Equal(deadline.AddSeconds(-1), f.ProofReadAtUtc);
        Assert.Equal(justBefore ? deadline.AddTicks(-1) : deadline, f.Now);
        if (justBefore)
        {
            Assert.True(result.IsSuccess);
            Assert.Equal(1u, f.Current.Version);
            Assert.Equal(request.Reason, Assert.Single(f.Reasons));
            return;
        }

        Assert.Equal(original, f.Current);
        Assert.Empty(f.Reasons);
        Assert.Equal(RequestErrors.ConcurrencyConflict, result.Error);
    }

    [Theory]
    [InlineData("read")]
    [InlineData("before")]
    [InlineData("attempt")]
    [InlineData("issue")]
    [InlineData("lock")]
    [InlineData("current")]
    [InlineData("delivery")]
    public async Task Recheck_identity_and_permission_including_after_waiting_and_before_delivery(string step)
    {
        using var f = new Fixture();
        switch (step)
        {
            case "read":
                f.OnRead = () => f.CanManage = false;
                Assert.Equal(AccessErrors.Wrong, (await f.Service.GetAsync(Ct)).Error);
                break;
            case "before":
                f.OnRead = () => f.Recent = false;
                Assert.Equal(AccessErrors.Wrong, (await f.Service.TestAsync(new(0, First), Ct)).Error);
                Assert.Empty(f.Attempts);
                break;
            case "attempt":
                f.OnAttempt = () => f.Actor = f.Actor with { SessionId = Guid.NewGuid() };
                Assert.Equal(AccessErrors.Wrong, (await f.Service.TestAsync(new(0, First), Ct)).Error);
                Assert.Null(f.Proof);
                break;
            case "issue":
                f.OnStore = () => f.CanManage = false;
                Assert.Equal(AccessErrors.Wrong, (await f.Service.TestAsync(new(0, First), Ct)).Error);
                break;
            case "current":
                Assert.True((await f.Service.SaveAsync(await TestKeyAsync(f), Ct)).IsSuccess);
                f.OnLock = () => f.CanManage = false;
                Assert.Equal(AccessErrors.Wrong, (await f.Service.TestAsync(new(1, null), Ct)).Error);
                Assert.Single(f.Reasons);
                return;
            default:
                var request = await TestKeyAsync(f);
                if (step == "delivery") f.OnCommit = () => f.Recent = false;
                else f.OnLock = () => f.Actor = f.Actor with { PeriodId = Guid.NewGuid() };
                Assert.Equal(AccessErrors.Wrong, (await f.Service.SaveAsync(request, Ct)).Error);
                if (step == "delivery") { Assert.Single(f.Reasons); return; }
                break;
        }
        Assert.Empty(f.Reasons);
    }

    [Fact]
    public async Task Failed_candidate_or_changed_version_preserves_the_existing_connection()
    {
        using var f = new Fixture();
        Assert.True((await f.Service.SaveAsync(await TestKeyAsync(f), Ct)).IsSuccess);
        var row = f.Current;
        Assert.True((await f.Service.TestAsync(new(1, " "), Ct)).IsFailure);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.TestAsync(new(0, Next), Ct)).Error);
        Assert.Single(f.Attempts);
        f.Accepted = false;
        var rejected = (await f.Service.TestAsync(new(1, Next), Ct)).Value;
        Assert.False(rejected.Success);
        Assert.Null(rejected.TestId);
        f.Accepted = true;
        f.Available = false;
        Assert.True((await f.Service.TestAsync(new(1, Next), Ct)).IsFailure);
        Assert.Equal(row, f.Current);
        f.Available = true;
        f.OnAttempt = () => f.Current = row with { Version = 2 };
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.TestAsync(new(1, Next), Ct)).Error);
        Assert.Equal(row.ProtectedKey, f.Current.ProtectedKey);
    }

    [Fact]
    public async Task Foreign_storage_cannot_supply_a_key_and_a_stale_candidate_cannot_overwrite_a_later_test()
    {
        using var f = new Fixture();
        Assert.True((await f.Service.SaveAsync(await TestKeyAsync(f), Ct)).IsSuccess);
        var original = f.Current;
        f.Current = original with { OrganizationId = Guid.NewGuid() };
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.GetAsync(Ct)).Error);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.TestAsync(new(1, null), Ct)).Error);
        Assert.Single(f.Attempts);
        f.Current = original;
        var candidate = await TestKeyAsync(f, Next);
        Assert.True((await f.Service.TestAsync(new(1, null), Ct)).Value.Success);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.SaveAsync(candidate, Ct)).Error);
        Assert.Equal(original.ProtectedKey, f.Current.ProtectedKey);
    }

    [Fact]
    public async Task Audit_rejects_secrets_and_test_ids_even_during_recovery()
    {
        using var f = new Fixture();
        Assert.True((await f.Service.SaveAsync(await TestKeyAsync(f), Ct)).IsSuccess);
        var request = await TestKeyAsync(f, Next);
        foreach (var value in new[] { First, Next, request.TestId!.Value.ToString("N").ToUpperInvariant() })
        {
            var bad = request with { Reason = $"Renovar {value}" };
            Assert.Equal(RequestErrors.InvalidRequest, (await f.Service.SaveAsync(bad, Ct)).Error);
        }
        Assert.Single(f.Reasons);
        f.Current = f.Current with { ProtectedKey = "lost" };
        Assert.True((await f.Service.SaveAsync(request with { Reason = First }, Ct)).IsSuccess);
        Assert.Equal("OpenRouter.Recovery", f.Reasons[^1]);
        Assert.DoesNotContain(f.Current.ProtectedKey!, f.Current.ToString());
        Assert.DoesNotContain(request.TestId.Value.ToString(), f.Proof!.ToString());
    }
}

using System.Diagnostics.Metrics;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>Dos copias comparten el anillo efímero y un doble que puede entregar incluso una entrada de otra organización.</summary>
public sealed class OrganizationOpenRouterConnectionProofStoreTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly ServiceProvider meters = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly FakeTimeProvider clock = new();
    private readonly EphemeralDataProtectionProvider ring = new();
    private readonly OpenRouterProofCacheDouble cache = new();
    private readonly TimeSpan lifetime = TimeSpan.FromSeconds(79);
    private readonly OrganizationOpenRouterProofScope scope = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    [Fact]
    public async Task Second_instance_requires_the_original_scope_even_when_the_cache_ignores_the_key()
    {
        var proof = Candidate();
        var writer = Instance();
        var reader = Instance();
        Assert.True(await writer.StoreAsync(proof, Ct));
        Assert.Equal(proof, await reader.ReadAsync(proof.Id, scope, Ct));
        var stored = cache.Key + Encoding.UTF8.GetString(cache.Value!);
        Assert.DoesNotContain("fake-key-for-test", stored);
        Assert.DoesNotContain(proof.ProtectedKey, stored);
        foreach (var id in new[] { proof.Id, scope.UserId, scope.SessionId, scope.PeriodId })
        {
            Assert.DoesNotContain(id.ToString("N"), stored, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(id.ToString(), stored, StringComparison.OrdinalIgnoreCase);
        }

        cache.Key = null;
        Assert.Null(await reader.ReadAsync(Guid.NewGuid(), scope, Ct));
        Assert.Null(await reader.ReadAsync(proof.Id, scope with { UserId = Guid.NewGuid() }, Ct));
        Assert.Null(await reader.ReadAsync(proof.Id, scope with { PeriodId = Guid.NewGuid() }, Ct));
        Assert.Null(await reader.ReadAsync(proof.Id, scope with { SessionId = Guid.NewGuid() }, Ct));
        var other = scope with { OrganizationId = Guid.NewGuid() };
        var second = Instance(new Tenant(other.OrganizationId));
        Assert.Null(await second.ReadAsync(proof.Id, other, Ct));
        Assert.Null(await second.ReadAsync(proof.Id, scope, Ct));
        Assert.False(await second.StoreAsync(proof, Ct));
        Assert.Null(await Instance(provider: new EphemeralDataProtectionProvider()).ReadAsync(proof.Id, scope, Ct));
        Assert.Equal(proof, await reader.ReadAsync(proof.Id, scope, Ct));
    }

    [Fact]
    public async Task Equal_ids_in_two_organizations_and_platform_have_different_keys_and_purposes()
    {
        var proof = Candidate();
        var first = Instance();
        Assert.True(await first.StoreAsync(proof, Ct));
        var firstKey = cache.Key;
        var other = scope with { OrganizationId = Guid.NewGuid() };
        var second = Instance(new Tenant(other.OrganizationId));
        Assert.True(await second.StoreAsync(proof with { Scope = other }, Ct));
        Assert.NotEqual(firstKey, cache.Key);
        var organizationKey = cache.Key;
        var platform = new OpenRouterConnectionProofStore(cache, new PayloadProtector(ring), new SecureTokenGenerator(), clock);
        cache.Key = null;
        Assert.Null(await platform.ReadAsync(proof.Id, scope.UserId, scope.SessionId, Ct));
        var general = new PendingOpenRouterConnection(proof.Id, scope.UserId, scope.SessionId, proof.Version,
            proof.ProtectedKey, proof.TestedAtUtc, proof.Validity);
        Assert.True(await platform.StoreAsync(general, Ct));
        Assert.NotEqual(organizationKey, cache.Key);
        cache.Key = null;
        Assert.Null(await first.ReadAsync(proof.Id, scope, Ct));
    }

    [Theory]
    [InlineData(4, 300, 4)]
    [InlineData(300, 300, 79)]
    [InlineData(300, 9, 9)]
    public async Task Neither_a_second_policy_nor_a_stale_cache_can_extend_the_earliest_deadline(
        int providerSeconds, int readerSeconds, int expectedSeconds)
    {
        var proof = Candidate() with { Validity = new(Now.AddSeconds(providerSeconds)) };
        var reader = Instance(duration: TimeSpan.FromSeconds(readerSeconds));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(await Instance().StoreAsync(proof, Ct));
        Assert.Equal(TimeSpan.FromSeconds(Math.Min(providerSeconds, lifetime.TotalSeconds) - 1), cache.Lifetime);
        clock.Advance(TimeSpan.FromSeconds(expectedSeconds - 1) - TimeSpan.FromTicks(1));
        Assert.Equal(proof, await reader.ReadAsync(proof.Id, scope, Ct));
        cache.BeforeRead = () => clock.Advance(TimeSpan.FromTicks(1));
        Assert.Null(await reader.ReadAsync(proof.Id, scope, Ct));
    }

    [Fact]
    public async Task A_partial_failure_or_changed_value_cannot_confirm_a_rotation()
    {
        var proof = Candidate();
        var store = Instance();
        cache.WriteTimeout = true;
        Assert.False(await store.StoreAsync(proof, Ct));
        cache.WriteTimeout = false;
        Assert.True(await store.StoreAsync(proof, Ct));
        cache.WriteTimeout = true;
        Assert.False(await store.StoreAsync(proof with { Version = 3 }, Ct));
        cache.WriteTimeout = false;
        cache.ReadTimeout = true;
        Assert.False(await store.StoreAsync(proof, Ct));
        Assert.Null(await Instance().ReadAsync(proof.Id, scope, Ct));
        cache.ReadTimeout = false;
        cache.Value = "broken"u8.ToArray();
        Assert.Null(await Instance().ReadAsync(proof.Id, scope, Ct));
        cache.BeforeRead = () => clock.Advance(lifetime);
        Assert.False(await store.StoreAsync(proof, Ct));
    }

    [Fact]
    public async Task A_lost_organization_after_the_wait_cannot_return_a_proof()
    {
        var tenant = new Tenant(scope.OrganizationId);
        var proof = Candidate();
        Assert.True(await Instance().StoreAsync(proof, Ct));
        cache.BeforeRead = () => tenant.TenantId = Guid.NewGuid();
        Assert.Null(await Instance(tenant).ReadAsync(proof.Id, scope, Ct));
    }

    [Fact]
    public async Task Invalid_or_incomplete_bindings_never_touch_the_cache_and_cancellation_propagates()
    {
        var proof = Candidate();
        var store = Instance();
        foreach (var invalid in new[]
        {
            proof with { Id = Guid.Empty }, proof with { Scope = scope with { SessionId = Guid.Empty } },
            proof with { Scope = scope with { UserId = Guid.Empty } }, proof with { Scope = scope with { PeriodId = Guid.Empty } },
            proof with { Scope = scope with { OrganizationId = Guid.Empty } }, proof with { ProtectedKey = " " },
            proof with { TestedAtUtc = Now.AddTicks(1) }, proof with { Validity = new(Now) },
            proof with { TestedAtUtc = DateTime.SpecifyKind(Now, DateTimeKind.Unspecified) },
        })
            Assert.False(await store.StoreAsync(invalid, Ct));
        Assert.False(await Instance(duration: TimeSpan.Zero).StoreAsync(proof, Ct));
        Assert.False(await Instance(new Tenant(scope.OrganizationId, TenantKind.Personal)).StoreAsync(proof, Ct));
        Assert.Null(cache.Key);
        using var stopped = new CancellationTokenSource();
        await stopped.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.StoreAsync(proof, stopped.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ReadAsync(proof.Id, scope, stopped.Token));
    }

    private PendingOrganizationOpenRouterConnection Candidate() =>
        new(Guid.CreateVersion7(), scope, 2, new PayloadProtector(ring).Protect("fake-key-for-test", scope.OrganizationId),
            Now, new(null));

    private OrganizationOpenRouterConnectionProofStore Instance(Tenant? tenant = null, TimeSpan? duration = null,
        IDataProtectionProvider? provider = null) =>
        new(new ResilientDistributedCache(cache,
            new CacheMetrics(meters.GetRequiredService<IMeterFactory>()), NullLogger<ResilientDistributedCache>.Instance, clock),
            new PayloadProtector(provider ?? ring), new SecureTokenGenerator(), tenant ?? new Tenant(scope.OrganizationId),
            clock, duration ?? lifetime);

    public void Dispose() => meters.Dispose();

    private sealed class Tenant(Guid organization, TenantKind kind = Domain.Tenancy.TenantKind.Business) : ITenantContext
    {
        public Guid? TenantId { get; set; } = organization;
        public TenantKind? TenantKind => kind;
        public Guid RequiredTenantId => TenantId!.Value;
    }
}

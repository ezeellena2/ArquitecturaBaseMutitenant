using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>El almacén simulado conserva incluso los valores vencidos para comprobar la vigencia al recuperar en otra copia.</summary>
public sealed class OpenRouterConnectionProofStoreTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly ServiceProvider meters = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly FakeTimeProvider clock = new();
    private readonly EphemeralDataProtectionProvider ring = new();
    private readonly Cache cache = new();

    [Fact]
    public async Task A_second_instance_can_recover_only_the_original_proof_with_the_same_session_and_ring()
    {
        var proof = Candidate();
        var writer = Instance();
        var reader = Instance();
        Assert.True(await writer.StoreAsync(proof, Ct));
        Assert.Equal(proof, await reader.ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        Assert.Null(await reader.ReadAsync(proof.Id, Guid.NewGuid(), proof.SessionId, Ct));
        Assert.Null(await reader.ReadAsync(proof.Id, proof.OperatorId, Guid.NewGuid(), Ct));
        Assert.Null(await reader.ReadAsync(proof.Id, proof.OperatorId, Guid.Empty, Ct));
        Assert.Null(await Instance(new EphemeralDataProtectionProvider()).ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        Assert.Equal(PlatformSession.RecentProofWindow, cache.Lifetime);
        var stored = cache.Key + Encoding.UTF8.GetString(cache.Value!);
        Assert.DoesNotContain("fictional-credential", stored);
        Assert.DoesNotContain(proof.ProtectedKey, stored);
        foreach (var id in new[] { proof.Id, proof.OperatorId, proof.SessionId })
        {
            Assert.DoesNotContain(id.ToString("N"), stored, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(id.ToString(), stored, StringComparison.OrdinalIgnoreCase);
        }

        cache.Key = null; // El doble entrega el mismo valor incluso al buscar otro identificador.
        Assert.Null(await reader.ReadAsync(Guid.NewGuid(), proof.OperatorId, proof.SessionId, Ct));
        Assert.Equal(proof, await reader.ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_earliest_deadline_is_absolute_even_if_the_cache_keeps_the_value(bool expiresFirst)
    {
        var lifetime = expiresFirst ? TimeSpan.FromSeconds(5) : PlatformSession.RecentProofWindow;
        var proof = Candidate() with
        {
            Validity = new(clock.GetUtcNow().UtcDateTime + (expiresFirst ? lifetime : lifetime + TimeSpan.FromMinutes(2))),
        };
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(await Instance().StoreAsync(proof, Ct));
        Assert.Equal(lifetime - TimeSpan.FromSeconds(1), cache.Lifetime);
        clock.Advance(lifetime - TimeSpan.FromSeconds(1) - TimeSpan.FromTicks(1));
        Assert.Equal(proof, await Instance().ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        clock.Advance(TimeSpan.FromTicks(1));
        Assert.Null(await Instance().ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        Assert.False(await Instance().StoreAsync(proof, Ct));
    }

    [Fact]
    public async Task Lost_writes_and_unconfirmed_or_different_contents_never_issue_a_receipt()
    {
        var proof = Candidate();
        var writer = Instance();
        cache.WriteTimeout = true;
        Assert.False(await writer.StoreAsync(proof, Ct));
        Assert.Null(cache.Value);
        cache.WriteTimeout = false;
        Assert.True(await writer.StoreAsync(proof, Ct));
        cache.WriteTimeout = true;
        Assert.False(await writer.StoreAsync(proof with { Version = 2 }, Ct));
        cache.WriteTimeout = false;
        cache.ReadTimeout = true;
        Assert.False(await writer.StoreAsync(proof, Ct));
        Assert.Null(await Instance().ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        cache.ReadTimeout = false;
        Assert.Equal(proof, await Instance().ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        cache.BeforeRead = () => clock.Advance(PlatformSession.RecentProofWindow);
        Assert.False(await writer.StoreAsync(proof, Ct));
    }

    [Fact]
    public async Task Other_purposes_corruption_and_missing_values_require_a_new_test()
    {
        var proof = Candidate();
        Assert.True(await Instance().StoreAsync(proof, Ct));
        var reader = Instance();
        var protector = new PayloadProtector(ring);
        var plain = protector.Unprotect(Encoding.UTF8.GetString(cache.Value!), proof.SessionId);
        var json = JsonSerializer.Serialize(proof);
        Assert.EndsWith(json, plain);
        var purpose = plain[..^json.Length];
        Assert.NotEmpty(purpose);
        foreach (var invalid in new[] { json, purpose + "{", purpose + "{}", purpose + "null" })
        {
            cache.Value = Encoding.UTF8.GetBytes(protector.Protect(invalid, proof.SessionId));
            Assert.Null(await reader.ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        }
        cache.Value = "corrupt"u8.ToArray();
        Assert.Null(await reader.ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
        cache.Value = null;
        Assert.Null(await reader.ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, Ct));
    }

    [Fact]
    public async Task Invalid_context_never_writes_and_cancellation_is_not_a_cache_miss()
    {
        var proof = Candidate();
        var store = Instance();
        Assert.False(await store.StoreAsync(proof with { OperatorId = Guid.Empty }, Ct));
        Assert.False(await store.StoreAsync(proof with { SessionId = Guid.Empty }, Ct));
        Assert.False(await store.StoreAsync(proof with { Id = Guid.Empty }, Ct));
        Assert.False(await store.StoreAsync(proof with { TestedAtUtc = proof.TestedAtUtc.AddSeconds(1) }, Ct));
        Assert.False(await store.StoreAsync(proof with { ProtectedKey = "" }, Ct));
        Assert.Null(cache.Key);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.StoreAsync(proof, canceled.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ReadAsync(proof.Id, proof.OperatorId, proof.SessionId, canceled.Token));
    }

    private PendingOpenRouterConnection Candidate() =>
        new(Guid.CreateVersion7(), Guid.NewGuid(), Guid.NewGuid(), 0,
            new PayloadProtector(ring).Protect("fictional-credential", PlatformOpenRouterConnection.ProtectionScope),
            clock.GetUtcNow().UtcDateTime, new(null));

    private OpenRouterConnectionProofStore Instance(IDataProtectionProvider? provider = null) =>
        new(new ResilientDistributedCache(cache, new CacheMetrics(meters.GetRequiredService<IMeterFactory>()),
            NullLogger<ResilientDistributedCache>.Instance, clock), new PayloadProtector(provider ?? ring), new SecureTokenGenerator(), clock);

    public void Dispose() => meters.Dispose();

    private sealed class Cache : IDistributedCache
    {
        public string? Key { get; set; }
        public byte[]? Value { get; set; }
        public TimeSpan? Lifetime { get; private set; }
        public bool ReadTimeout { get; set; }
        public bool WriteTimeout { get; set; }
        public Action? BeforeRead { get; set; }

        public Task<byte[]?> GetAsync(string key, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (ReadTimeout) throw new TimeoutException();
            BeforeRead?.Invoke();
            return Task.FromResult(Key is null || Key == key ? Value : null);
        }

        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (WriteTimeout) throw new TimeoutException();
            Key = key;
            Value = value;
            Lifetime = options.AbsoluteExpirationRelativeToNow;
            return Task.CompletedTask;
        }

        public byte[]? Get(string key) => throw new NotSupportedException();
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw new NotSupportedException();
        public void Refresh(string key) => throw new NotSupportedException();
        public Task RefreshAsync(string key, CancellationToken token = default) => throw new NotSupportedException();
        public void Remove(string key) => throw new NotSupportedException();
        public Task RemoveAsync(string key, CancellationToken token = default) => throw new NotSupportedException();
    }
}

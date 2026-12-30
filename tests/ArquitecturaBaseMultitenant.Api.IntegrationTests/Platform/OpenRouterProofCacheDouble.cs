using Microsoft.Extensions.Caching.Distributed;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>Conserva el último valor incluso vencido, simula escrituras perdidas y permite devolver una entrada ajena.</summary>
internal sealed class OpenRouterProofCacheDouble : IDistributedCache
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

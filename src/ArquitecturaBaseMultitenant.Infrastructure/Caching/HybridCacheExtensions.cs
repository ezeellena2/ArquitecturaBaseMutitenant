using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// La fábrica que llena HybridCache lee en un scope propio, con su contexto y su conexión. La usa sólo
/// <see cref="SharedCache"/>; TransactionBoundaryTests vigila que nadie más llene la caché.
/// </summary>
internal static class HybridCacheExtensions
{
    /// <summary>
    /// Lo cacheado en <paramref name="key"/>, o lo que lee <paramref name="read"/> desde un scope nuevo. Cuando
    /// <paramref name="shouldCache"/> es provisto (por ejemplo <c>s:&lt;slug&gt;</c>, KAN-470), el miss sondea con
    /// <see cref="HybridCacheEntryFlags.DisableDistributedCacheWrite"/> y persiste en Redis únicamente si el valor cargado
    /// cumple la condición, evitando escribir <see langword="null"/> para subdominios aleatorios.
    /// </summary>
    public static async ValueTask<TValue> GetOrCreateInOwnScopeAsync<TState, TValue>(
        this HybridCache cache,
        string key,
        IServiceScopeFactory scopes,
        TState state,
        Func<IServiceProvider, TState, CancellationToken, Task<TValue>> read,
        HybridCacheEntryOptions options,
        IEnumerable<string> tags,
        CancellationToken cancellationToken,
        Func<TValue, bool>? shouldCache = null)
    {
        ArgumentNullException.ThrowIfNull(cache);

        if (shouldCache is null)
        {
            return await cache.GetOrCreateAsync(
                key,
                (scopes, state, read),
                static async (factory, token) =>
                {
                    using var _ = CacheReadScope.Enter();
                    await using var scope = factory.scopes.CreateAsyncScope();
                    return await factory.read(scope.ServiceProvider, factory.state, token);
                },
                options,
                tags,
                cancellationToken);
        }

        var probeOptions = new HybridCacheEntryOptions
        {
            Expiration = options.Expiration,
            Flags = options.Flags | HybridCacheEntryFlags.DisableDistributedCacheWrite,
        };
        var loadedInFactory = false;
        var result = await cache.GetOrCreateAsync(
            key,
            (scopes, state, read),
            async (factory, token) =>
            {
                loadedInFactory = true;
                using var _ = CacheReadScope.Enter();
                await using var scope = factory.scopes.CreateAsyncScope();
                return await factory.read(scope.ServiceProvider, factory.state, token);
            },
            probeOptions,
            tags,
            cancellationToken);

        if (loadedInFactory && shouldCache(result))
        {
            await cache.SetAsync(key, result, options, tags, cancellationToken);
        }

        return result;
    }
}

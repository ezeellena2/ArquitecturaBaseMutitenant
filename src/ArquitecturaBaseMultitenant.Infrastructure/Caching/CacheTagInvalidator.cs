using Microsoft.Extensions.Caching.Hybrid;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Después del commit, invalida en Redis las etiquetas cuyas generaciones avanzó la transacción (ADR 0052). No usa el
/// token del pedido: lo confirmado se invalida aunque el cliente se haya ido. Si Redis falla, los accesos quedan protegidos por
/// sus generaciones. Los datos comunes tienen vencimiento absoluto.
/// </summary>
internal sealed class CacheTagInvalidator(HybridCache cache)
{
    internal async Task InvalidateAsync(string[] tags, long? database)
    {
        ArgumentNullException.ThrowIfNull(tags);
        if (tags.Length == 0) return;
        using (CacheMetrics.BeginInvalidation())
        {
            if (database is { } id)
            {
                var identity = CacheKeyFormat.Generations([id]);
                foreach (var key in tags.SelectMany(CacheKeys.InvalidatedBy).Distinct(StringComparer.Ordinal))
                    await cache.RemoveAsync(SharedCache.Key(key, identity), CancellationToken.None);
            }

            await cache.RemoveByTagAsync(tags, CancellationToken.None);
        }
    }
}

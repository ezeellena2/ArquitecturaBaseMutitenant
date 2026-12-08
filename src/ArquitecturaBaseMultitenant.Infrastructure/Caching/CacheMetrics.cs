using System.Diagnostics.Metrics;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Métricas de la caché compartida (ADR 0052): aciertos, misses, lecturas directas, caídas de Redis e invalidaciones
/// fallidas; también las admisiones de cuotas que contaron en PostgreSQL (E9) y la ventana reciente de rechazos <c>OOM</c>
/// (<c>noeviction</c>, KAN-470) para degradar <c>/health</c>. Sin claves ni identificadores en sus dimensiones.
/// </summary>
internal sealed class CacheMetrics
{
    internal const string MeterName = "ArquitecturaBaseMultitenant.Cache";
    internal static readonly TimeSpan OomDegradedWindow = TimeSpan.FromMinutes(1);

    // Una invalidación de HybridCache escribe en Redis; su fallo cuenta como invalidación, no como escritura.
    private static readonly AsyncLocal<bool> Invalidation = new();

    private readonly Counter<long> _hits;
    private readonly Counter<long> _misses;
    private readonly Counter<long> _directReads;
    private readonly Counter<long> _fallbacks;
    private readonly Counter<long> _invalidationFailures;
    private readonly Counter<long> _rateLimitFallbacks;
    private long _oomUntilUtcTicks;

    public CacheMetrics(IMeterFactory meters)
    {
        ArgumentNullException.ThrowIfNull(meters);
        var meter = meters.Create(MeterName);
        _hits = meter.CreateCounter<long>("arquitecturabasemt.cache.hits");
        _misses = meter.CreateCounter<long>("arquitecturabasemt.cache.misses");
        _directReads = meter.CreateCounter<long>("arquitecturabasemt.cache.direct_reads");
        _fallbacks = meter.CreateCounter<long>("arquitecturabasemt.cache.fallbacks");
        _invalidationFailures = meter.CreateCounter<long>("arquitecturabasemt.cache.invalidation_failures");
        _rateLimitFallbacks = meter.CreateCounter<long>("arquitecturabasemt.rate_limit.fallbacks");
    }

    internal static bool Invalidating => Invalidation.Value;

    internal void Read(bool loaded) => (loaded ? _misses : _hits).Add(1);

    internal void DirectRead() => _directReads.Add(1);

    internal void Fallback() => _fallbacks.Add(1);

    internal void InvalidationFailed() => _invalidationFailures.Add(1);

    internal void RateLimitFallback() => _rateLimitFallbacks.Add(1);

    internal void ObserveException(Exception exception, TimeProvider timeProvider)
    {
        if (!IsRedisOutOfMemory(exception))
        {
            return;
        }

        var untilTicks = timeProvider.GetUtcNow().UtcDateTime.Add(OomDegradedWindow).Ticks;
        while (true)
        {
            var current = Interlocked.Read(ref _oomUntilUtcTicks);
            if (untilTicks <= current || Interlocked.CompareExchange(ref _oomUntilUtcTicks, untilTicks, current) == current)
            {
                break;
            }
        }
    }

    internal bool HasRecentOom(TimeProvider timeProvider)
    {
        var untilTicks = Interlocked.Read(ref _oomUntilUtcTicks);
        return untilTicks > 0 && timeProvider.GetUtcNow().UtcDateTime.Ticks < untilTicks;
    }

    internal static bool IsRedisOutOfMemory(Exception exception) =>
        exception is RedisException
        && (exception.Message.StartsWith("OOM ", StringComparison.OrdinalIgnoreCase)
            || exception.Message.Contains("OOM command not allowed", StringComparison.OrdinalIgnoreCase));

    /// <summary>Marca lo que corre adentro como invalidación, hasta que se descarta.</summary>
    internal static IDisposable BeginInvalidation()
    {
        Invalidation.Value = true;
        return new InvalidationScope();
    }

    private sealed class InvalidationScope : IDisposable
    {
        public void Dispose() => Invalidation.Value = false;
    }
}

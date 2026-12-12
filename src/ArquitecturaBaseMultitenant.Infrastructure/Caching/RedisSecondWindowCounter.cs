using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Contador compartido por ventana de un segundo en Redis (para ritmo de salida por canal). Si Redis no está o falla,
/// devuelve <see langword="null"/> para que quien lo llama use el respaldo atómico en PostgreSQL.
/// </summary>
internal sealed partial class RedisSecondWindowCounter(RedisWindowQuotaCounter counter,
    CacheMetrics metrics, TimeProvider timeProvider, ILogger<RedisSecondWindowCounter> logger) : ISecondWindowCounter
{
    private long _useDurableUntilTicks;

    public async Task<bool?> TryAdmitAsync(string key, int limit, DateTime expiresAtUtc, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (limit <= 0) return false;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (nowUtc.Ticks < Interlocked.Read(ref _useDurableUntilTicks)) return null;
        try
        {
            var admitted = await counter.AdmitAsync([new RedisWindowQuotaBucket(key, limit, expiresAtUtc)], 1);
            return admitted.Admitted;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            // Cubre el segundo en curso y el siguiente para no reiniciar la cuenta si Redis vuelve dentro de la misma ventana.
            var untilTicks = nowUtc.AddSeconds(2).Ticks;
            while (true)
            {
                var current = Interlocked.Read(ref _useDurableUntilTicks);
                if (untilTicks <= current || Interlocked.CompareExchange(ref _useDurableUntilTicks, untilTicks, current) == current) break;
            }

            metrics.ObserveException(exception, timeProvider);
            metrics.RateLimitFallback();
            LogFallback(logger, exception.GetType().Name);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Second window counter fell back to the database: {ExceptionType}")]
    private static partial void LogFallback(ILogger logger, string exceptionType);
}

internal sealed class DurableOnlySecondWindowCounter : ISecondWindowCounter
{
    public Task<bool?> TryAdmitAsync(string key, int limit, DateTime expiresAtUtc, CancellationToken cancellationToken) =>
        Task.FromResult<bool?>(null);
}

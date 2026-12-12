using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Settings;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// El contador compartido de cuotas en Redis (E9, ADR 0052). Un script admite el pedido en todas sus cuotas a la vez y sólo
/// suma si todas tienen lugar. Las claves llevan la aplicación y el ambiente, la etiqueta <c>{rl}</c> (un Redis con cluster
/// las ubica juntas) y vencen después de su ventana. Recuerda lo último que vio de cada cuota para sembrar el respaldo de
/// PostgreSQL si Redis cae; al volver, mientras duren las ventanas de la caída, sube cada cuota a lo que contó PostgreSQL.
/// </summary>
internal sealed partial class RedisRateLimitCounter(RedisWindowQuotaCounter counter,
    IServiceScopeFactory scopes, CacheMetrics metrics, TimeProvider timeProvider, ILogger<RedisRateLimitCounter> logger)
    : IRateLimitCounter
{
    private const int MaxRemembered = 50_000;
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PruneEvery = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<string, Seen> _seen = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<RateLimitProfile, long> _recoveringUntilTicks = new();
    private long _prunedAtTicks;

    public async Task<RateLimitTally?> TryAdmitAsync(IReadOnlyList<RateLimitBucket> buckets,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        try
        {
            var floors = await DurableFloorsAsync(buckets, nowUtc, cancellationToken);
            var windows = buckets.Select((bucket, index) =>
                new RedisWindowQuotaBucket(bucket.Key, bucket.Quota.PermitLimit, bucket.Window.EndUtc + Grace, floors[index])).ToArray();
            var tally = await counter.AdmitAsync(windows, 1);
            Remember(buckets, tally.Counts, nowUtc);
            return tally;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            // KAN-115: mientras dure la ventana de cada perfil afectado, solo ese perfil lee primero PostgreSQL al
            // volver Redis; un corte en un perfil de 60 s no fuerza lecturas a la base en los demás ni por 15 minutos.
            foreach (var bucket in buckets)
            {
                var until = bucket.Window.EndUtc.Ticks;
                _recoveringUntilTicks.AddOrUpdate(bucket.Profile, until, (_, current) => Math.Max(current, until));
            }

            metrics.ObserveException(exception, timeProvider);
            metrics.RateLimitFallback();
            LogFallback(logger, exception.GetType().Name);
            return null;
        }
    }

    public IReadOnlyList<int> LastSeen(IReadOnlyList<RateLimitBucket> buckets)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        return [.. buckets.Select(bucket =>
            _seen.TryGetValue(bucket.Key, out var seen) && seen.ExpiresAtUtc > nowUtc ? seen.Count : 0)];
    }

    private async Task<int[]> DurableFloorsAsync(IReadOnlyList<RateLimitBucket> buckets, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var floors = new int[buckets.Count];
        List<int>? recovering = null;
        for (var index = 0; index < buckets.Count; index++)
        {
            if (_recoveringUntilTicks.TryGetValue(buckets[index].Profile, out var until) && nowUtc.Ticks < until)
            {
                recovering ??= new List<int>(buckets.Count);
                recovering.Add(index);
            }
        }

        if (recovering is null) return floors;

        string[] keys = [.. recovering.Select(index => buckets[index].Key)];
        await using var scope = scopes.CreateAsyncScope();
        var counted = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().RateLimitCounters
            .AsNoTracking()
            .Where(counter => keys.Contains(counter.Key))
            .ToDictionaryAsync(counter => counter.Key, counter => counter.Count, StringComparer.Ordinal, cancellationToken);
        foreach (var index in recovering)
            floors[index] = counted.GetValueOrDefault(buckets[index].Key);
        return floors;
    }

    private void Remember(IReadOnlyList<RateLimitBucket> buckets, IReadOnlyList<int> counts, DateTime nowUtc)
    {
        if (_seen.Count >= MaxRemembered && nowUtc.Ticks - Interlocked.Read(ref _prunedAtTicks) > PruneEvery.Ticks)
        {
            Interlocked.Exchange(ref _prunedAtTicks, nowUtc.Ticks);
            foreach (var expired in _seen.Where(entry => entry.Value.ExpiresAtUtc <= nowUtc))
                _seen.TryRemove(expired.Key, out _);
        }

        for (var index = 0; index < buckets.Count; index++)
        {
            if (_seen.Count >= MaxRemembered) return;
            var seen = new Seen(counts[index], buckets[index].Window.EndUtc);
            _seen.AddOrUpdate(buckets[index].Key, seen, (_, previous) => previous.Count > seen.Count ? previous : seen);
        }
    }

    private readonly record struct Seen(int Count, DateTime ExpiresAtUtc);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rate limit admission fell back to the database: {ExceptionType}")]
    private static partial void LogFallback(ILogger logger, string exceptionType);
}

/// <summary>Sin Redis configurado (el exportador OpenAPI y los proveedores técnicos), cada admisión cuenta en PostgreSQL.</summary>
internal sealed class DurableOnlyRateLimitCounter : IRateLimitCounter
{
    public Task<RateLimitTally?> TryAdmitAsync(IReadOnlyList<RateLimitBucket> buckets, CancellationToken cancellationToken) =>
        Task.FromResult<RateLimitTally?>(null);

    public IReadOnlyList<int> LastSeen(IReadOnlyList<RateLimitBucket> buckets) =>
        [.. buckets.Select(_ => 0)];
}

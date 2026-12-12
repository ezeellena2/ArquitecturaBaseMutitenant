using ArquitecturaBaseMultitenant.Application.Models.Settings;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>Admite un lote de cuotas opacas en Redis con la misma partición de clúster que las cuotas HTTP.</summary>
internal sealed class RedisWindowQuotaCounter(RedisConnection connection, IOptions<CacheOptions> options)
{
    // ARGV empieza con la cantidad; por cada clave siguen el tope, el vencimiento Unix en milisegundos y el piso ya contado.
    private const string AdmitScript = """
        local admitted = 1
        local amount = tonumber(ARGV[1])
        local counts = {}
        local hasNewFloor = {}
        for i = 1, #KEYS do
          local current = tonumber(redis.call('GET', KEYS[i]) or '0')
          local floor = tonumber(ARGV[3 * i + 1])
          if not current or current < 0 or current ~= math.floor(current) or current > 2147483647 then
            return redis.error_reply('ERR Invalid quota counter')
          end
          hasNewFloor[i] = floor > current
          counts[i] = math.max(current, floor)
          if counts[i] > tonumber(ARGV[3 * i - 1]) - amount then admitted = 0 end
        end
        for i = 1, #KEYS do
          if admitted == 1 then counts[i] = counts[i] + amount end
          if admitted == 1 or hasNewFloor[i] then
            redis.call('SET', KEYS[i], counts[i], 'PXAT', ARGV[3 * i])
          end
        end
        table.insert(counts, 1, admitted)
        return counts
        """;

    public async Task<RateLimitTally> AdmitAsync(IReadOnlyList<RedisWindowQuotaBucket> buckets, int amount)
    {
        ArgumentNullException.ThrowIfNull(buckets);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        var keys = new RedisKey[buckets.Count];
        var arguments = new RedisValue[1 + 3 * buckets.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var prefix = options.Value.KeyPrefix + "{rl}:";
        arguments[0] = amount;
        for (var index = 0; index < buckets.Count; index++)
        {
            var bucket = buckets[index];
            bucket.Validate();
            if (!seen.Add(bucket.Key)) throw new ArgumentException("Each quota key must occur once.", nameof(buckets));
            keys[index] = prefix + bucket.Key;
            arguments[3 * index + 1] = bucket.Limit;
            arguments[3 * index + 2] = new DateTimeOffset(bucket.ExpiresAtUtc).ToUnixTimeMilliseconds();
            arguments[3 * index + 3] = bucket.Floor;
        }

        var database = (await connection.GetAsync()).GetDatabase();
        var result = (RedisResult[])(await database.ScriptEvaluateAsync(AdmitScript, keys, arguments))!;
        return new RateLimitTally((int)result[0] == 1, [.. result.Skip(1).Select(count => (int)count)]);
    }
}

internal readonly record struct RedisWindowQuotaBucket(string Key, int Limit, DateTime ExpiresAtUtc, int Floor = 0)
{
    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Key);
        ArgumentOutOfRangeException.ThrowIfNegative(Limit);
        ArgumentOutOfRangeException.ThrowIfNegative(Floor);
        if (ExpiresAtUtc.Kind != DateTimeKind.Utc || ExpiresAtUtc < DateTime.UnixEpoch.AddMilliseconds(1))
            throw new ArgumentException("The expiry must be a UTC instant after the Unix epoch.", nameof(ExpiresAtUtc));
    }
}

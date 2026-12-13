using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Las marcas de turno compartidas entre copias (ADR 0080 §2): un script deja el id con vencimiento si no hay otro o ya es el
/// suyo, y otro la borra solo si sigue siendo suya, como los lugares exclusivos (<see cref="RedisExclusiveSlots"/>). Las
/// claves llevan la aplicación y el ambiente y la etiqueta <c>{turn}</c>. Si Redis no responde, abre: tomar da true y soltar
/// no hace nada, porque una organización nunca se queda sin turno; el turno de más se descarta cuando otro tiene la marca.
/// </summary>
internal sealed partial class RedisOrganizationTurnMarks(
    RedisConnection connection,
    IOptions<CacheOptions> options,
    TimeProvider timeProvider,
    ILogger<RedisOrganizationTurnMarks> logger,
    CacheMetrics? metrics = null) : IOrganizationTurnMarks
{
    // KEYS: la marca. ARGV: el id del turno y el vencimiento en milisegundos.
    private const string HoldScript = """
        local current = redis.call('GET', KEYS[1])
        if current and current ~= ARGV[1] then return 0 end
        redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
        return 1
        """;
    private const string ReleaseScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then return redis.call('DEL', KEYS[1]) end
        return 0
        """;

    public async Task<bool> TryHoldAsync(string key, Guid turnId, TimeSpan expiry, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ct.ThrowIfCancellationRequested();
        try
        {
            var database = (await connection.GetAsync()).GetDatabase();
            var held = await database.ScriptEvaluateAsync(HoldScript, [Key(key)],
                [turnId.ToString("N"), (long)expiry.TotalMilliseconds]);
            return (long)held == 1;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            metrics?.ObserveException(exception, timeProvider);
            LogOpened(logger, exception.GetType().Name);
            return true;
        }
    }

    public async Task ReleaseAsync(string key, Guid turnId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        try
        {
            var database = (await connection.GetAsync()).GetDatabase();
            await database.ScriptEvaluateAsync(ReleaseScript, [Key(key)], [turnId.ToString("N")]);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException or ObjectDisposedException)
        {
            // La marca vence sola.
            LogReleaseFailed(logger, exception.GetType().Name);
        }
    }

    private RedisKey Key(string key) => options.Value.KeyPrefix + "{turn}:" + key;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Organization turn mark opened without Redis: {ExceptionType}")]
    private static partial void LogOpened(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Organization turn mark release failed: {ExceptionType}")]
    private static partial void LogReleaseFailed(ILogger logger, string exceptionType);
}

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
    // La marca guarda «id|cuándo corre» (milisegundos Unix). KEYS: la marca. ARGV: el id, el vencimiento en milisegundos,
    // cuándo corre el turno y si reemplaza a uno agendado para más tarde (1) o no (0).
    private const string HoldScript = """
        local current = redis.call('GET', KEYS[1])
        if current then
            local separator = string.find(current, '|', 1, true)
            local id = separator and string.sub(current, 1, separator - 1) or current
            local due = separator and tonumber(string.sub(current, separator + 1)) or 0
            if id ~= ARGV[1] and (ARGV[4] ~= '1' or due <= tonumber(ARGV[3])) then return 0 end
        end
        redis.call('SET', KEYS[1], ARGV[1] .. '|' .. ARGV[3], 'PX', ARGV[2])
        return 1
        """;
    private const string ReleaseScript = """
        local current = redis.call('GET', KEYS[1])
        if current and (current == ARGV[1] or string.sub(current, 1, #ARGV[1] + 1) == ARGV[1] .. '|') then
            return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    public async Task<bool> TryHoldAsync(string key, Guid turnId, DateTimeOffset dueAt, bool replaceLater, TimeSpan expiry,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ct.ThrowIfCancellationRequested();
        try
        {
            var database = (await connection.GetAsync()).GetDatabase();
            var held = await database.ScriptEvaluateAsync(HoldScript, [Key(key)],
                [turnId.ToString("N"), (long)expiry.TotalMilliseconds, dueAt.ToUnixTimeMilliseconds(), replaceLater ? 1 : 0]);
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

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Los lugares exclusivos compartidos entre copias (ADR 0064 §4): <c>SET NX</c> con vencimiento y un valor propio de quien
/// lo toma. Mientras lo tiene, la copia lo renueva; si <c>RenewScript</c> devuelve <c>0</c>, señaliza la pérdida del lease,
/// registra una advertencia y frena la renovación (<c>KAN-470</c>); al soltarlo lo borra solo si sigue siendo suyo. Si la
/// copia se cae, el lugar vence solo. Las claves llevan la aplicación y el ambiente y la etiqueta <c>{slot}</c>. Si Redis no
/// responde al tomarlo, el lugar es de la copia (ADR 0058).
/// </summary>
internal sealed partial class RedisExclusiveSlots(
    RedisConnection connection,
    IOptions<CacheOptions> options,
    LocalExclusiveSlots local,
    TimeProvider timeProvider,
    ILogger<RedisExclusiveSlots> logger,
    CacheMetrics? metrics = null) : IExclusiveSlots
{
    internal static readonly TimeSpan Expiry = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan RenewEvery = TimeSpan.FromSeconds(10);

    // KEYS: el lugar. ARGV: el valor de quien lo tomó y, al renovar, el vencimiento en milisegundos.
    private const string RenewScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then return redis.call('PEXPIRE', KEYS[1], ARGV[2]) end
        return 0
        """;
    private const string ReleaseScript = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then return redis.call('DEL', KEYS[1]) end
        return 0
        """;

    public async Task<IExclusiveSlot?> TryTakeAsync(string scope, Guid holderId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        cancellationToken.ThrowIfCancellationRequested();
        RedisKey key = options.Value.KeyPrefix + "{slot}:" + scope + ":" + holderId.ToString("N");
        RedisValue token = Guid.NewGuid().ToString("N");
        try
        {
            var database = (await connection.GetAsync()).GetDatabase();
            if (!await database.StringSetAsync(key, token, expiry: Expiry, when: When.NotExists)) return null;
            return new Slot(database, key, token, timeProvider, logger, metrics);
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException)
        {
            metrics?.ObserveException(exception, timeProvider);
            LogFallback(logger, exception.GetType().Name);
            return await local.TryTakeAsync(scope, holderId, cancellationToken);
        }
    }

    private sealed class Slot : IExclusiveSlot
    {
        private readonly IDatabase _database;
        private readonly RedisKey _key;
        private readonly RedisValue _token;
        private readonly TimeProvider _clock;
        private readonly ILogger _logger;
        private readonly CacheMetrics? _metrics;
        private readonly CancellationTokenSource _stop = new();
        private readonly CancellationTokenSource _lost = new();
        private readonly Task _renewal;
        private int _leaseLost;
        private int _released;

        public Slot(
            IDatabase database,
            RedisKey key,
            RedisValue token,
            TimeProvider clock,
            ILogger logger,
            CacheMetrics? metrics)
        {
            (_database, _key, _token, _clock, _logger, _metrics) = (database, key, token, clock, logger, metrics);
            LeaseLost = _lost.Token;
            using (ExecutionContext.SuppressFlow()) _renewal = Task.Run(RenewAsync, CancellationToken.None);
        }

        public bool IsLeaseLost => Volatile.Read(ref _leaseLost) != 0;

        public CancellationToken LeaseLost { get; }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            await _stop.CancelAsync();
            await _renewal;
            _stop.Dispose();
            _lost.Dispose();
            try
            {
                await _database.ScriptEvaluateAsync(ReleaseScript, [_key], [_token]);
            }
            catch (Exception exception) when (exception is RedisException or TimeoutException or ObjectDisposedException)
            {
                // Sin Redis, o con la conexión ya cerrada por el apagado del host, no se puede borrar: el lugar vence solo.
                LogReleaseFailed(_logger, exception.GetType().Name);
            }
        }

        private async Task RenewAsync()
        {
            try
            {
                while (true)
                {
                    await Task.Delay(RenewEvery, _clock, _stop.Token);
                    try
                    {
                        var renewed = await _database.ScriptEvaluateAsync(
                            RenewScript,
                            [_key],
                            [_token, (long)Expiry.TotalMilliseconds]);
                        if ((long)renewed == 0)
                        {
                            // La marca va al final: quien la ve en true encuentra el aviso escrito y LeaseLost cancelado.
                            LogLeaseLost(_logger);
                            try
                            {
                                await _lost.CancelAsync();
                            }
                            finally
                            {
                                Volatile.Write(ref _leaseLost, 1);
                            }

                            return;
                        }
                    }
                    catch (Exception exception) when (exception is RedisException or TimeoutException)
                    {
                        _metrics?.ObserveException(exception, _clock);
                        LogRenewalFailed(_logger, exception.GetType().Name);
                    }
                    catch (ObjectDisposedException exception)
                    {
                        // El apagado del host ya cerró la conexión: no hay con qué renovar y el lugar vence solo.
                        LogRenewalFailed(_logger, exception.GetType().Name);
                        return;
                    }
                }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                // Soltado: deja de renovar.
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exclusive slot fell back to this copy: {ExceptionType}")]
    private static partial void LogFallback(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exclusive slot renewal failed: {ExceptionType}")]
    private static partial void LogRenewalFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exclusive slot lease was lost in Redis; renewal stopped")]
    private static partial void LogLeaseLost(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Exclusive slot release failed: {ExceptionType}")]
    private static partial void LogReleaseFailed(ILogger logger, string exceptionType);
}

using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// La conexión compartida a Redis (ADR 0052): se abre una vez, sin esperar al servidor, y falla rápido mientras no
/// responde. Así una caída nunca frena el arranque ni demora un pedido más que el timeout de una operación; al volver,
/// reconecta sola. La comparten la caché y su health check.
/// </summary>
internal sealed class RedisConnection(IOptions<CacheOptions> options) : IDisposable, IAsyncDisposable
{
    private readonly Lazy<Task<IConnectionMultiplexer>> _connection = new(() => ConnectAsync(options.Value));

    internal Task<IConnectionMultiplexer> GetAsync() => _connection.Value;

    internal static ConfigurationOptions Configuration(CacheOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var configuration = ConfigurationOptions.Parse(options.ConnectionString);
        configuration.AbortOnConnectFail = false;
        configuration.BacklogPolicy = BacklogPolicy.FailFast;
        configuration.ConnectTimeout = options.ConnectTimeoutMilliseconds;
        configuration.SyncTimeout = options.OperationTimeoutMilliseconds;
        configuration.AsyncTimeout = options.OperationTimeoutMilliseconds;
        return configuration;
    }

    public void Dispose()
    {
        if (_connection.IsValueCreated && _connection.Value.IsCompletedSuccessfully)
            _connection.Value.Result.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection.IsValueCreated && _connection.Value.IsCompletedSuccessfully)
        {
            var connection = await _connection.Value.ConfigureAwait(false);
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }

    internal async Task<string?> TryPublishLiteralAsync(string channel, string payload)
    {
        try
        {
            var connection = await GetAsync().ConfigureAwait(false);
            await connection.GetSubscriber()
                .PublishAsync(RedisChannel.Literal(channel), payload)
                .ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (IsTransientFailure(exception))
        {
            return exception.GetType().Name;
        }
    }

    internal async Task<(IAsyncDisposable? Subscription, string? FailureExceptionType)> TrySubscribeLiteralAsync(
        string channel,
        Action<string> onMessage,
        Action<string>? onUnsubscribeFailure = null)
    {
        try
        {
            var connection = await GetAsync().ConfigureAwait(false);
            var queue = await connection.GetSubscriber()
                .SubscribeAsync(RedisChannel.Literal(channel))
                .ConfigureAwait(false);
            queue.OnMessage(message =>
            {
                if (!message.Message.IsNull)
                {
                    onMessage(message.Message.ToString());
                }
            });
            return (new LiteralSubscription(queue, onUnsubscribeFailure), null);
        }
        catch (Exception exception) when (IsTransientFailure(exception))
        {
            return (null, exception.GetType().Name);
        }
    }

    private static bool IsTransientFailure(Exception exception) =>
        exception is RedisException or TimeoutException or ObjectDisposedException;

    private static async Task<IConnectionMultiplexer> ConnectAsync(CacheOptions options) =>
        await ConnectionMultiplexer.ConnectAsync(Configuration(options));

    private sealed class LiteralSubscription(ChannelMessageQueue queue, Action<string>? onUnsubscribeFailure) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await queue.UnsubscribeAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (IsTransientFailure(exception))
            {
                onUnsubscribeFailure?.Invoke(exception.GetType().Name);
            }
        }
    }
}

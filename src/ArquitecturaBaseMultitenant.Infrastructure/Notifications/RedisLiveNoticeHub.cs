using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Notifications;

/// <summary>Una suscripción Redis por alcance activo, compartida por todas las conexiones de esta copia.</summary>
internal sealed partial class RedisLiveNoticeHub(TimeProvider clock, ILogger<RedisLiveNoticeHub> logger,
    IOptions<CacheOptions> cache, RedisConnection? redis = null) : ILiveNoticeFeed
{
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions Wire = CreateWireOptions();
    private readonly Lock _gate = new();
    private readonly Dictionary<LiveNoticeAddress, Scope> _scopes = [];
    private IConnectionMultiplexer? _observedConnection;
    private long _connectionEpoch;

    public ILiveNoticeSubscription Subscribe(IReadOnlyList<LiveNoticeAddress> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        var subscriber = new Subscriber(this);
        lock (_gate)
        {
            foreach (var address in addresses.Distinct())
            {
                if (!_scopes.TryGetValue(address, out var scope))
                {
                    scope = new Scope(address, ChannelName(address));
                    _scopes.Add(address, scope);
                }

                scope.Subscribers.Add(subscriber);
                subscriber.Scopes.Add(scope);
            }
        }

        return subscriber;
    }

    internal async Task PublishAsync(LiveNoticeAddress address, LiveNotice notice)
    {
        if (redis is null)
        {
            return;
        }

        var payload = JsonSerializer.Serialize(new RedisPayload(notice.Kind, notice.Id, notice.CompanyId), Wire);
        if (await redis.TryPublishLiteralAsync(ChannelName(address), payload) is { } failure)
        {
            LogRedisUnavailable(logger, failure);
        }
    }

    internal string ChannelName(LiveNoticeAddress address) => cache.Value.KeyPrefix + (address.Audience switch
    {
        LiveNoticeAudience.Tenant => $"mt:live:t:{address.Id:D}",
        LiveNoticeAudience.User => $"mt:live:u:{address.Id:D}",
        LiveNoticeAudience.Platform => "mt:live:p",
        _ => throw new ArgumentOutOfRangeException(nameof(address)),
    });

    private async Task<bool> EnsureConnectedAsync(Scope scope, CancellationToken ct)
    {
        if (redis is null)
        {
            return false;
        }

        await scope.Network.WaitAsync(ct);
        try
        {
            if (scope.Subscription is not null && scope.Subscriber is { } active)
            {
                return active.IsConnected(RedisChannel.Literal(scope.Channel));
            }

            var now = clock.GetUtcNow();
            if (scope.NextAttempt > now)
            {
                return false;
            }

            scope.NextAttempt = now + RetryInterval;
            var (subscription, failure) = await redis.TrySubscribeLiteralAsync(scope.Channel,
                payload => Broadcast(scope, payload), error => LogRedisUnavailable(logger, error));
            if (subscription is null)
            {
                if (failure is not null)
                {
                    LogRedisUnavailable(logger, failure);
                }

                return false;
            }

            scope.Subscription = subscription;
            var connection = await redis.GetAsync();
            ObserveConnection(connection);
            scope.Subscriber = connection.GetSubscriber();
            return scope.Subscriber.IsConnected(RedisChannel.Literal(scope.Channel));
        }
        finally
        {
            scope.Network.Release();
        }
    }

    private void ObserveConnection(IConnectionMultiplexer connection)
    {
        lock (_gate)
        {
            if (_observedConnection is not null)
            {
                return;
            }

            _observedConnection = connection;
            connection.ConnectionFailed += RecordConnectionGap;
        }
    }

    private void RecordConnectionGap(object? sender, ConnectionFailedEventArgs outage)
    {
        if (outage.ConnectionType == ConnectionType.Subscription)
        {
            Interlocked.Increment(ref _connectionEpoch);
        }
    }

    private void Broadcast(Scope scope, string payload)
    {
        if (payload.Length > 256)
        {
            return;
        }

        RedisPayload? decoded;
        try
        {
            decoded = JsonSerializer.Deserialize<RedisPayload>(payload, Wire);
        }
        catch (JsonException)
        {
            return;
        }

        if (decoded is null || !Enum.IsDefined(decoded.Topic) || decoded.Id == Guid.Empty || decoded.CompanyId == Guid.Empty)
        {
            return;
        }

        var delivery = new LiveNoticeDelivery(scope.Address, new LiveNotice(decoded.Topic, decoded.Id, decoded.CompanyId));
        lock (_gate)
        {
            foreach (var subscriber in scope.Subscribers)
            {
                subscriber.Enqueue(delivery);
            }
        }
    }

    private async ValueTask RemoveAsync(Subscriber subscriber)
    {
        List<Scope> unused = [];
        lock (_gate)
        {
            foreach (var scope in subscriber.Scopes)
            {
                scope.Subscribers.Remove(subscriber);
                if (scope.Subscribers.Count == 0)
                {
                    unused.Add(scope);
                }
            }
        }

        foreach (var scope in unused)
        {
            await CloseIfUnusedAsync(scope);
        }
    }

    private async Task CloseIfUnusedAsync(Scope scope)
    {
        await scope.Network.WaitAsync();
        try
        {
            lock (_gate)
            {
                if (scope.Subscribers.Count != 0)
                {
                    return;
                }
            }

            if (scope.Subscription is { } subscription)
            {
                await subscription.DisposeAsync();
                scope.Subscription = null;
                scope.Subscriber = null;
                scope.NextAttempt = default;
            }

            lock (_gate)
            {
                // Un stream que abrió durante el unsubscribe espera este mismo semáforo y vuelve a conectar.
                if (scope.Subscribers.Count == 0 && _scopes.TryGetValue(scope.Address, out var current)
                    && ReferenceEquals(scope, current))
                {
                    _scopes.Remove(scope.Address);
                }
            }
        }
        finally
        {
            scope.Network.Release();
        }
    }

    private static JsonSerializerOptions CreateWireOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        options.Converters.Add(new JsonStringEnumConverter<LiveNoticeKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Live notices use the Redis fallback ({FailureType})")]
    private static partial void LogRedisUnavailable(ILogger logger, string failureType);

    private sealed record RedisPayload(LiveNoticeKind Topic, Guid Id, Guid? CompanyId);

    private sealed class Scope(LiveNoticeAddress address, string channel)
    {
        public LiveNoticeAddress Address { get; } = address;
        public string Channel { get; } = channel;
        public List<Subscriber> Subscribers { get; } = [];
        // No se obtiene AvailableWaitHandle: el semáforo queda administrado y puede estar en uso al salir el último stream.
        public SemaphoreSlim Network { get; } = new(1, 1);
        public IAsyncDisposable? Subscription { get; set; }
        public ISubscriber? Subscriber { get; set; }
        public DateTimeOffset NextAttempt { get; set; }
    }

    private sealed class Subscriber(RedisLiveNoticeHub hub) : ILiveNoticeSubscription
    {
        private readonly Channel<LiveNoticeDelivery> _channel = Channel.CreateBounded<LiveNoticeDelivery>(new BoundedChannelOptions(32)
        {
            SingleReader = true,
            AllowSynchronousContinuations = false,
        });
        private readonly long _initialEpoch = Volatile.Read(ref hub._connectionEpoch);
        private int _overflow;
        private int _closed;

        public List<Scope> Scopes { get; } = [];
        public ChannelReader<LiveNoticeDelivery> Deliveries => _channel.Reader;
        public bool ConnectionHadGap => Volatile.Read(ref hub._connectionEpoch) != _initialEpoch;

        public async Task<bool> EnsureConnectedAsync(CancellationToken cancellationToken)
        {
            var connected = true;
            foreach (var scope in Scopes)
            {
                connected &= await hub.EnsureConnectedAsync(scope, cancellationToken);
            }

            return connected;
        }

        public void Enqueue(LiveNoticeDelivery delivery)
        {
            if (!_channel.Writer.TryWrite(delivery))
            {
                Interlocked.Exchange(ref _overflow, 1);
            }
        }

        public bool TakeOverflow() => Interlocked.Exchange(ref _overflow, 0) != 0;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _closed, 1) == 0)
            {
                _channel.Writer.TryComplete();
                await hub.RemoveAsync(this);
            }
        }
    }
}

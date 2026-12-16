using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Notificador de turnos activos del Asistente en dos vías sin estado de negocio (<c>ADR 0077 §1</c>, <c>KAN-455</c>):
/// señal inmediata en memoria dentro de la misma copia y Redis Pub/Sub (<c>mt:assistant:turn:{turnId}</c>, payload fijo
/// <c>"u"</c> o <c>"s"</c> sin PII) entre réplicas, con respaldo durante una caída de Redis
/// (<c>ADR 0058</c>).
/// </summary>
internal sealed partial class RedisAssistantTurnNotifier(
    TimeProvider clock,
    ILogger<RedisAssistantTurnNotifier> logger,
    RedisConnection? redis = null) : IAssistantTurnNotifier
{
    internal const string UpdatePayload = "u";
    internal const string StopPayload = "s";

    private readonly ConcurrentDictionary<Guid, TurnHub> _hubs = new();

    internal static string ChannelName(Guid turnId) => $"mt:assistant:turn:{turnId:D}";

    public Task NotifyUpdatedAsync(Guid turnId, CancellationToken cancellationToken) =>
        NotifyCoreAsync(turnId, isStop: false);

    public Task NotifyStopAsync(Guid turnId, CancellationToken cancellationToken) =>
        NotifyCoreAsync(turnId, isStop: true);

    public Task<IAssistantTurnSignalSubscription> SubscribeUpdatesAsync(Guid turnId, CancellationToken cancellationToken) =>
        SubscribeCoreAsync(turnId, wakeOnUpdate: true);

    public Task<IAssistantTurnSignalSubscription> SubscribeStopAsync(Guid turnId, CancellationToken cancellationToken) =>
        SubscribeCoreAsync(turnId, wakeOnUpdate: false);

    private async Task NotifyCoreAsync(Guid turnId, bool isStop)
    {
        if (_hubs.TryGetValue(turnId, out var hub))
        {
            hub.Notify(isStop);
        }

        if (redis is null)
        {
            return;
        }

        var payload = isStop ? StopPayload : UpdatePayload;
        if (await redis.TryPublishLiteralAsync(ChannelName(turnId), payload).ConfigureAwait(false) is { } failureType)
        {
            LogPublishFallback(logger, failureType);
        }
    }

    private async Task<IAssistantTurnSignalSubscription> SubscribeCoreAsync(Guid turnId, bool wakeOnUpdate)
    {
        var subscriber = new LocalSubscriber(wakeOnUpdate, clock);
        var hub = _hubs.GetOrAdd(turnId, static _ => new TurnHub());
        hub.Add(subscriber);

        RedisConnection.LiteralSubscription? remoteSubscription = null;
        if (redis is not null)
        {
            var (subscription, failureType) = await redis.TrySubscribeLiteralAsync(
                    ChannelName(turnId),
                    payload => OnRedisMessage(subscriber, payload),
                    unsubscribeFailure => LogSubscribeFallback(logger, unsubscribeFailure),
                    wakeOnUpdate ? () => subscriber.Signal(isStop: false) : null)
                .ConfigureAwait(false);
            remoteSubscription = subscription;
            if (failureType is not null)
            {
                LogSubscribeFallback(logger, failureType);
            }
        }

        return new Subscription(this, turnId, subscriber, remoteSubscription);
    }

    private static void OnRedisMessage(LocalSubscriber subscriber, string payload)
    {
        if (string.Equals(payload, StopPayload, StringComparison.Ordinal)
            || string.Equals(payload, "stop", StringComparison.Ordinal))
        {
            subscriber.Signal(isStop: true);
        }
        else if (string.Equals(payload, UpdatePayload, StringComparison.Ordinal)
            || string.Equals(payload, "frame", StringComparison.Ordinal))
        {
            subscriber.Signal(isStop: false);
        }
    }

    private async Task UnsubscribeAsync(Guid turnId, LocalSubscriber subscriber, IAsyncDisposable? remoteSubscription)
    {
        RemoveSubscriber(turnId, subscriber);
        if (remoteSubscription is not null)
        {
            await remoteSubscription.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void RemoveSubscriber(Guid turnId, LocalSubscriber subscriber)
    {
        if (!_hubs.TryGetValue(turnId, out var hub))
        {
            return;
        }

        if (hub.Remove(subscriber))
        {
            _hubs.TryRemove(KeyValuePair.Create(turnId, hub));
        }
    }

    private sealed class TurnHub
    {
        private readonly Lock _gate = new();
        private readonly List<LocalSubscriber> _subscribers = [];

        public void Add(LocalSubscriber subscriber)
        {
            lock (_gate)
            {
                _subscribers.Add(subscriber);
            }
        }

        public bool Remove(LocalSubscriber subscriber)
        {
            lock (_gate)
            {
                _subscribers.Remove(subscriber);
                return _subscribers.Count == 0;
            }
        }

        public void Notify(bool isStop)
        {
            LocalSubscriber[] snapshot;
            lock (_gate)
            {
                if (_subscribers.Count == 0)
                {
                    return;
                }

                snapshot = [.. _subscribers];
            }

            foreach (var subscriber in snapshot)
            {
                subscriber.Signal(isStop);
            }
        }
    }

    private sealed class LocalSubscriber(bool wakeOnUpdate, TimeProvider clock)
    {
        private readonly Lock _gate = new();
        private bool _signaled;
        private TaskCompletionSource<bool>? _waiter;

        public void Signal(bool isStop)
        {
            if (!isStop && !wakeOnUpdate)
            {
                return;
            }

            TaskCompletionSource<bool>? active;
            lock (_gate)
            {
                if (_waiter is { } current)
                {
                    _waiter = null;
                    active = current;
                }
                else
                {
                    _signaled = true;
                    active = null;
                }
            }

            active?.TrySetResult(true);
        }

        public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            TaskCompletionSource<bool> waiter;
            lock (_gate)
            {
                if (_signaled)
                {
                    _signaled = false;
                    return true;
                }

                waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiter = waiter;
            }

            using var delay = new CancellationTokenSource(timeout, clock);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, delay.Token);
            await using var registration = linked.Token.Register(
                static state => ((WaiterRegistration)state!).Cancel(),
                new WaiterRegistration(this, waiter));

            var signaled = await waiter.Task.ConfigureAwait(false);
            if (!signaled)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            return signaled;
        }

        private void CancelWaiter(TaskCompletionSource<bool> waiter)
        {
            lock (_gate)
            {
                if (!ReferenceEquals(_waiter, waiter))
                {
                    return;
                }

                _waiter = null;
            }

            waiter.TrySetResult(false);
        }

        private sealed record WaiterRegistration(LocalSubscriber Owner, TaskCompletionSource<bool> Waiter)
        {
            public void Cancel() => Owner.CancelWaiter(Waiter);
        }
    }

    private sealed class Subscription(
        RedisAssistantTurnNotifier owner,
        Guid turnId,
        LocalSubscriber subscriber,
        RedisConnection.LiteralSubscription? remoteSubscription) : IAssistantTurnSignalSubscription
    {
        private int _disposed;
        public bool RemoteUnavailable => remoteSubscription?.IsConnected != true;

        public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
            subscriber.WaitAsync(timeout, cancellationToken);

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            await owner.UnsubscribeAsync(turnId, subscriber, remoteSubscription).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant turn Redis signal publish skipped; local signal remains active: {ExceptionType}")]
    private static partial void LogPublishFallback(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant turn Redis signal subscription unavailable: {ExceptionType}")]
    private static partial void LogSubscribeFallback(ILogger logger, string exceptionType);
}

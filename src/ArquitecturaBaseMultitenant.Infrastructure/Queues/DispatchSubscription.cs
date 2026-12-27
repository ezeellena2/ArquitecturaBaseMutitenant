using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Atiende una entrega y dice qué hacer con ella: confirmarla, dejarla para más tarde o rechazarla.</summary>
internal delegate Task<DispatchDecision> DispatchHandler(
    string origin, Guid lineage, string queue, Guid eventId, string contract, CancellationToken ct);

/// <summary>Una suscripción explícita. El llamador solo habilita las colas que esta copia puede ejecutar.</summary>
internal sealed class DispatchSubscription(ConnectionFactory factory, DispatchMetrics metrics, TimeProvider clock,
    IReadOnlyDictionary<string, bool>? workSubscriptions = null, bool prepareLocal = false, RabbitMqHealthCheck? health = null,
    Action? resumed = null)
{
    public async Task RunAsync(string origin, string queue, ushort concurrency, DispatchHandler handler, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfZero(concurrency);
        if (!QueuedMessageDefinition.IsValidQueueName(queue)) throw new ArgumentException("Unknown queue.", nameof(queue));
        if (factory.AutomaticRecoveryEnabled) throw new InvalidOperationException("Use explicit channel recovery.");
        bool before = false, lost = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                // Se espera antes de juntarlos: al suscribirse, lo de antes ya quedó atendido.
                var cut = await ConsumeAsync(origin, queue, concurrency, handler, Subscribed, ct);
                lost |= cut;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception failure) when (DispatchPublisher.IsDisconnect(failure))
            {
                lost = true;
                metrics.Offline.Add(1);
            }

            if (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(2), clock, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            }
        }

        // La cola pudo volver vacía. Un simple corte de red también avisa: quien recupera mira los datos, no la cola. Si el canal lo cerró
        // esta copia porque no pudo con un mensaje, por ejemplo con la base caída, la cola sigue como estaba y no hay nada que recuperar.
        void Subscribed()
        {
            if (before && lost) resumed?.Invoke();
            (before, lost) = (true, false);
        }
    }

    /// <summary>Verdadero si la suscripción la cortó RabbitMQ, y falso si la cerró esta copia porque no pudo con un mensaje.</summary>
    private async Task<bool> ConsumeAsync(string origin, string queue, ushort concurrency, DispatchHandler handler, Action subscribed,
        CancellationToken ct)
    {
        using var lifetime = new CancellationTokenSource();
        var inFlight = new InFlight();
        using var serial = new SemaphoreSlim(1);
        await using var conn = await factory.CreateConnectionAsync(ct);
        DispatchWire.CheckBroker(conn);
        await using var intake = await conn.CreateChannelAsync(new CreateChannelOptions(false, false, consumerDispatchConcurrency: concurrency), ct);
        await using var outbound = await conn.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await intake.BasicQosAsync(0, concurrency, false, ct);
        var ending = new Ending();
        intake.ChannelShutdownAsync += ending.CutAsync;
        outbound.ChannelShutdownAsync += ending.CutAsync;
        var consumer = new AsyncEventingBasicConsumer(intake);
        consumer.UnregisteredAsync += ending.CutAsync;
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            // El cierre del canal devuelve al broker las entregas que ya no se admiten.
            if (!inFlight.TryEnter(ending.Ended, ct)) return;
            try
            {
                var valid = DispatchWire.TryRead(queue, delivery, out var pointer, workSubscriptions);
                if (delivery.Redelivered) metrics.Redelivered.Add(1);
                var decision = new DispatchDecision(DispatchAction.Reject);
                if (valid)
                    decision = queue == QueuesRegistration.WorkQueueName && workSubscriptions?.TryGetValue(pointer.Contract, out var enabled) == true && !enabled
                        ? new DispatchDecision(DispatchAction.Forward)
                        : await handler(origin, pointer.Lineage, queue, pointer.Id, pointer.Contract, lifetime.Token);

                // Serializar escrituras por canal. Cada ACK confirma solo su entrega, incluso fuera de orden.
                await serial.WaitAsync(lifetime.Token);
                try { await CompleteAsync(pointer, decision, intake, outbound, delivery.DeliveryTag, lifetime.Token); }
                finally { serial.Release(); }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception)
            {
                // Cerrar ambos canales devuelve los mensajes sin ACK, incluido un diferido sin confirmación.
                metrics.Failed.Add(1);
                ending.Close();
            }
            finally
            {
                inFlight.Exit();
            }
        };
        try
        {
            if (queue == QueuesRegistration.WorkQueueName) await SubscribeWorkAsync(intake, consumer, ct);
            await intake.BasicConsumeAsync("dispatch." + queue, false, consumer, ct);
            health?.Subscribed(queue);
            subscribed();
            try { await ending.Ended.WaitAsync(ct); }
            finally { health?.Disconnected(queue); }
        }
        finally
        {
            // Un fallo vecino o el apagado no deben interrumpir un cierre durable que ya empezó.
            try { await inFlight.StopAsync().WaitAsync(TimeSpan.FromSeconds(10), clock, CancellationToken.None); }
            catch (TimeoutException) { await lifetime.CancelAsync(); }
        }

        return ending.WasCut;
    }

    private async Task SubscribeWorkAsync(IChannel channel, AsyncEventingBasicConsumer consumer, CancellationToken ct)
    {
        foreach (var (contract, enabled) in workSubscriptions ?? new Dictionary<string, bool>())
        {
            var route = DispatchWire.WorkRoute(contract);
            if (prepareLocal)
                await DispatchDevelopment.DeclareAsync(channel, route, QueuesRegistration.WorkQueueName, ct);
            if (enabled)
                await channel.BasicConsumeAsync(route, false, consumer, ct);
        }
    }

    /// <summary>El final de una suscripción, y si la terminó RabbitMQ o la cerró esta copia.</summary>
    private sealed class Ending
    {
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _cut;

        internal Task Ended => _ended.Task;

        internal bool WasCut => _cut;

        internal void Close() => _ended.TrySetResult();

        internal Task CutAsync(object sender, AsyncEventArgs args)
        {
            _cut = true;
            _ended.TrySetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class InFlight
    {
        private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _active;
        private bool _stopping;

        internal bool TryEnter(Task ended, CancellationToken ct)
        {
            lock (_drained)
            {
                if (_stopping || ct.IsCancellationRequested || ended.IsCompleted) return false;
                _active++;
                return true;
            }
        }

        internal void Exit()
        {
            lock (_drained)
                if (--_active == 0 && _stopping) _drained.TrySetResult();
        }

        internal Task StopAsync()
        {
            lock (_drained)
            {
                _stopping = true;
                if (_active == 0) _drained.TrySetResult();
                return _drained.Task;
            }
        }
    }

    private async Task CompleteAsync(DispatchWire pointer, DispatchDecision decision, IChannel intake,
        IChannel outbound, ulong tag, CancellationToken ct)
    {
        if (decision.Action == DispatchAction.Forward)
        {
            // Confirmar la copia persistente antes del ACK. Si se corta en medio, se repite el mismo ID.
            await (pointer with { Dedicated = true }).PublishAsync(outbound, null, ct);
        }
        else if (decision.Action == DispatchAction.Defer)
        {
            var due = decision.RetryAt ?? throw new InvalidOperationException("Missing retry deadline.");
            await pointer.PublishAsync(outbound, due > clock.GetUtcNow() ? due : null, ct);
            metrics.Deferred.Add(1);
        }
        else if (decision.Action != DispatchAction.Ack)
        {
            await intake.BasicRejectAsync(tag, false, ct);
            metrics.Rejected.Add(1);
            return;
        }
        await intake.BasicAckAsync(tag, false, ct);
    }
}

using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

internal delegate Task<DispatchDecision> DispatchHandler(
    string origin, Guid lineage, string queue, Guid eventId, string contract, CancellationToken ct);

/// <summary>Una suscripción explícita. El llamador solo habilita las colas que esta copia puede ejecutar.</summary>
internal sealed class DispatchSubscription(ConnectionFactory factory, DispatchMetrics metrics, TimeProvider clock)
{
    public async Task RunAsync(string origin, string queue, ushort concurrency, DispatchHandler handler, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfZero(concurrency);
        if (!QueuedMessageDefinition.IsValidQueueName(queue)) throw new ArgumentException("Unknown queue.", nameof(queue));
        if (factory.AutomaticRecoveryEnabled) throw new InvalidOperationException("Use explicit channel recovery.");
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(origin, queue, concurrency, handler, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception failure) when (DispatchPublisher.IsDisconnect(failure))
            {
                metrics.Offline.Add(1);
            }

            if (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(2), clock, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            }
        }
    }

    private async Task ConsumeAsync(string origin, string queue, ushort concurrency, DispatchHandler handler, CancellationToken ct)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var serial = new SemaphoreSlim(1);
        await using var conn = await factory.CreateConnectionAsync(ct);
        var options = new CreateChannelOptions(false, false, consumerDispatchConcurrency: concurrency);
        await using var intake = await conn.CreateChannelAsync(options, ct);
        await using var outbound = await conn.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await intake.BasicQosAsync(0, concurrency, false, ct);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        intake.ChannelShutdownAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        outbound.ChannelShutdownAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        var consumer = new AsyncEventingBasicConsumer(intake);
        consumer.UnregisteredAsync += (_, _) => { ended.TrySetResult(); return Task.CompletedTask; };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                var valid = DispatchWire.TryRead(queue, delivery, out var pointer);
                if (delivery.Redelivered) metrics.Redelivered.Add(1);
                var decision = valid
                    ? await handler(origin, pointer.Lineage, queue, pointer.Id, pointer.Contract, lifetime.Token)
                    : new DispatchDecision(DispatchAction.Reject);

                // Serializar escrituras por canal. Cada ACK confirma solo su entrega, incluso fuera de orden.
                await serial.WaitAsync(lifetime.Token);
                try { await CompleteAsync(pointer, decision, intake, outbound, delivery.DeliveryTag, lifetime.Token); }
                finally { serial.Release(); }
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                // Cerrar ambos canales devuelve los mensajes sin ACK, incluido un diferido sin confirmación.
                metrics.Failed.Add(1);
                ended.TrySetResult();
            }
        };
        try
        {
            await intake.BasicConsumeAsync("dispatch." + queue, false, consumer, ct);
            await ended.Task.WaitAsync(ct);
        }
        finally
        {
            await lifetime.CancelAsync();
        }
    }

    private async Task CompleteAsync(DispatchWire pointer, DispatchDecision decision, IChannel intake,
        IChannel outbound, ulong tag, CancellationToken ct)
    {
        if (decision.Action == DispatchAction.Defer)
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

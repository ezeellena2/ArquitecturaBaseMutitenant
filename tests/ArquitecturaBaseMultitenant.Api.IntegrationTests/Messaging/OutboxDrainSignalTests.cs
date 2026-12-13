using System.Collections.Concurrent;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// B5 (KAN-401, KAN-422, ADR 0076): comprueba que <c>UnitOfWork</c> encole una única señal <see cref="DrainOutbox"/>
/// cuando la transacción agrega filas <see cref="OutboxMessage"/>, que un rollback no deje ninguna señal, que con
/// <c>Messaging:Outbox:DrainInBackground=true</c> el correo salga en menos de 1 s tras el commit, y que un vencimiento
/// lejano (&gt; 10 s) agende una sola señal por réplica salvo que aparezca uno más cercano.
/// </summary>
public sealed class OutboxDrainSignalTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Commit_enqueues_one_signal_even_for_multiple_rows_and_rollback_leaves_zero()
    {
        var recordingQueue = new RecordingMessageQueue();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IMessageQueue>();
                services.AddScoped<IMessageQueue>(_ => recordingQueue);
            });
        });
        using var _ = host.CreateClient();

        // 1. Transacción sin OutboxMessage -> 0 señales.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var noOutbox = await unitOfWork.ExecuteInTransactionAsync(
                _ => Task.FromResult(Result.Success()),
                CommitPolicy.OnSuccess,
                Ct);
            Assert.True(noOutbox.IsSuccess);
        }

        Assert.Equal(0, recordingQueue.ImmediateDrainSignals);

        // 2. Transacción con 1 OutboxMessage -> 1 señal.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var single = await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                outbox.Enqueue(OutboxChannel.Email, "{\"To\":\"uno@example.test\",\"Subject\":\"S\",\"TextBody\":\"1\"}",
                    options: new OutboxEnqueueOptions(DiscardAfterUtc: nowUtc.AddDays(1)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(single.IsSuccess);
        }

        Assert.Equal(1, recordingQueue.ImmediateDrainSignals);

        // 3. Transacción con 2 OutboxMessage -> 1 sola señal adicional.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var pair = await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                var options = new OutboxEnqueueOptions(DiscardAfterUtc: nowUtc.AddDays(1));
                outbox.Enqueue(OutboxChannel.Email, "{\"To\":\"dos@example.test\",\"Subject\":\"S\",\"TextBody\":\"2\"}", options: options);
                outbox.Enqueue(OutboxChannel.Email, "{\"To\":\"tres@example.test\",\"Subject\":\"S\",\"TextBody\":\"3\"}", options: options);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(pair.IsSuccess);
        }

        Assert.Equal(2, recordingQueue.ImmediateDrainSignals);

        // 4. Rollback real contra Wolverine/PostgreSQL (con DrainInBackground=true): no queda ni OutboxMessage ni sobre de DrainOutbox.
        await using var realQueueHost = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true"));
        using var __ = realQueueHost.CreateClient();

        var envelopesBefore = await CountDrainEnvelopesAsync();
        var rolledBackChannel = $"rb-{Guid.NewGuid():N}"[..24];

        await using (var scope = realQueueHost.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var failed = await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                db.OutboxMessages.Add(OutboxMessage.Enqueue(rolledBackChannel, "ciphertext", nowUtc, discardAfterUtc: nowUtc.AddDays(1)));
                return Task.FromResult(Result.Failure(Error.Conflict("Test.Rollback", "Rollback.")));
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(failed.IsFailure);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteInTransactionAsync<Result>(_ =>
                {
                    var nowUtc = clock.GetUtcNow().UtcDateTime;
                    db.OutboxMessages.Add(OutboxMessage.Enqueue(rolledBackChannel, "ciphertext", nowUtc, discardAfterUtc: nowUtc.AddDays(1)));
                    throw new InvalidOperationException("Simulated commit failure.");
                }, CommitPolicy.OnSuccess, Ct));
        }

        Assert.Equal(envelopesBefore, await CountDrainEnvelopesAsync());
    }

    private static readonly TimeSpan SignalBound = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task With_drain_in_background_enabled_committed_email_leaves_by_the_signal_long_before_the_poll()
    {
        var isolatedChannel = $"fast-{Guid.NewGuid():N}"[..24];
        var sender = new NotifyingChannelSender(isolatedChannel);

        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.UseSetting("Queues:FallbackPollSeconds", "30");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
            });
        });
        using var _ = host.CreateClient();

        // Calienta la conexión LISTEN/NOTIFY y la generación dinámica del adaptador de Wolverine antes de medir.
        var warmupWaiter = sender.WaitForPayloadAsync("warmup-payload");
        await EnqueuePayloadAsync(host.Services, isolatedChannel, "warmup-payload");
        await warmupWaiter.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        var measuredPayload = $"fast-email-{Guid.NewGuid():N}";
        var deliveryWaiter = sender.WaitForPayloadAsync(measuredPayload);
        var stopwatch = Stopwatch.StartNew();

        await EnqueuePayloadAsync(host.Services, isolatedChannel, measuredPayload);
        // Lo que se prueba es que sale por la señal y no por la consulta de respaldo (30 s). Localmente tarda menos de 1 s;
        // el tope de 5 s deja margen a un runner cargado del CI, donde 1 s fallaba sin que la señal faltara (13/12).
        await deliveryWaiter.WaitAsync(SignalBound, Ct);
        stopwatch.Stop();

        Assert.True(
            stopwatch.Elapsed < SignalBound,
            $"El mensaje tardó {stopwatch.Elapsed.TotalMilliseconds:F0} ms desde el commit; por la señal debía salir en menos de {SignalBound.TotalSeconds:F0} s.");
    }

    [Fact]
    public async Task An_unready_key_ring_defers_the_outbox_and_the_scheduled_signal_delivers_when_it_is_ready()
    {
        const string channel = "ring-drain-probe";
        const string payload = "held-until-the-ring-is-ready";
        var sender = new NotifyingChannelSender(channel);
        var keyRing = new SwitchableKeyRing();
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        await using var host = isolated.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.UseSetting("Queues:KeyRingRetrySeconds", "3");
            builder.UseSetting("Queues:ScheduledPollSeconds", "1");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
                services.RemoveAll<IKeyRingReadiness>();
                services.AddSingleton<IKeyRingReadiness>(keyRing);
            });
        });
        using var _ = host.CreateClient();

        // Ya había un mensaje guardado al empezar el pase, como al arrancar una nueva réplica.
        await EnqueuePayloadAsync(host.Services, channel, payload, enqueueSignal: false);
        var delivery = sender.WaitForPayloadAsync(payload);
        await host.Services.GetRequiredService<IOutboxDrain>().DrainAsync(Ct);

        await keyRing.ScheduledCheck.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Assert.False(delivery.IsCompleted);

        // El sobre que agendó el drenaje despierta la entrega sin otro pedido.
        keyRing.MarkReady();
        await delivery.WaitAsync(TimeSpan.FromSeconds(15), Ct);
    }

    [Fact]
    public async Task Future_due_beyond_ten_seconds_schedules_once_per_replica_unless_an_earlier_due_arrives()
    {
        var isolatedChannel = $"sched-{Guid.NewGuid():N}"[..24];
        var sender = new NotifyingChannelSender(isolatedChannel);
        var recordingQueue = new RecordingMessageQueue();

        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
                services.RemoveAll<IMessageQueue>();
                services.AddScoped<IMessageQueue>(_ => recordingQueue);
            }));
        using var _ = host.CreateClient();

        var nowUtc = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await EnqueuePayloadAsync(host.Services, isolatedChannel, "later-30s", notBeforeUtc: nowUtc.AddSeconds(30));

        var drain = host.Services.GetRequiredService<IOutboxDrain>();
        await drain.DrainAsync(Ct);
        Assert.Single(recordingQueue.DelayedSignals);

        // Otro drenaje con la misma o posterior fecha futura no duplica el sobre agendado.
        await EnqueuePayloadAsync(host.Services, isolatedChannel, "later-45s", notBeforeUtc: nowUtc.AddSeconds(45));
        await drain.DrainAsync(Ct);
        Assert.Single(recordingQueue.DelayedSignals);

        // Si entra una fila que vence antes (p. ej. +15 s < +30 s), la réplica agenda la más cercana.
        await EnqueuePayloadAsync(host.Services, isolatedChannel, "earlier-15s", notBeforeUtc: nowUtc.AddSeconds(15));
        await drain.DrainAsync(Ct);
        Assert.Equal(2, recordingQueue.DelayedSignals.Count);
        Assert.True(recordingQueue.DelayedSignals[1] < recordingQueue.DelayedSignals[0]);

        // Corte a los 30 s: cuando queda trabajo listo al cumplirse el plazo, reencola una señal inmediata.
        await EnqueuePayloadAsync(host.Services, isolatedChannel, "cutoff-one");
        await EnqueuePayloadAsync(host.Services, isolatedChannel, "cutoff-two");
        var immediateBeforeCutoff = recordingQueue.ImmediateDrainSignals;
        var concreteDrain = Assert.IsType<OutboxDrain>(drain);
        await concreteDrain.DrainWithCutoffAsync(TimeSpan.Zero, Ct);
        Assert.Equal(immediateBeforeCutoff + 1, recordingQueue.ImmediateDrainSignals);
    }

    private static async Task EnqueuePayloadAsync(
        IServiceProvider rootServices,
        string channel,
        string payload,
        DateTime? notBeforeUtc = null,
        bool enqueueSignal = true)
    {
        await using var scope = rootServices.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
        var unitOfWork = enqueueSignal
            ? scope.ServiceProvider.GetRequiredService<IUnitOfWork>()
            : ActivatorUtilities.CreateInstance<UnitOfWork>(scope.ServiceProvider,
                Options.Create(new OutboxOptions { DrainInBackground = false }));

        var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var result = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            outbox.Enqueue(channel, payload, options: new OutboxEnqueueOptions(
                DiscardAfterUtc: (notBeforeUtc ?? nowUtc).AddDays(1),
                NotBeforeUtc: notBeforeUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private async Task<long> CountDrainEnvelopesAsync()
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM messaging.wolverine_outgoing_envelopes WHERE message_type = 'messaging.drain-outbox')
                 + (SELECT count(*) FROM messaging.wolverine_queue_outbox WHERE message_type = 'messaging.drain-outbox')
                 + (SELECT count(*) FROM messaging.wolverine_queue_outbox_scheduled WHERE message_type = 'messaging.drain-outbox')
            """, connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    private sealed class SwitchableKeyRing : IKeyRingReadiness
    {
        private readonly TaskCompletionSource _scheduledCheck = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _checks;

        public Task ScheduledCheck => _scheduledCheck.Task;

        public void MarkReady() => _ready.TrySetResult();

        public async Task<bool> MatchesAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _checks) == 2)
            {
                _scheduledCheck.TrySetResult();
                await _ready.Task.WaitAsync(cancellationToken);
            }

            return _ready.Task.IsCompletedSuccessfully;
        }
    }

    private sealed class RecordingMessageQueue : IMessageQueue
    {
        private int _immediateDrainSignals;

        public int ImmediateDrainSignals => Volatile.Read(ref _immediateDrainSignals);

        public List<TimeSpan> DelayedSignals { get; } = [];

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage
        {
            if (message is DrainOutbox)
            {
                Interlocked.Increment(ref _immediateDrainSignals);
            }

            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage
        {
            if (message is DrainOutbox)
            {
                lock (DelayedSignals)
                {
                    DelayedSignals.Add(delay);
                }
            }

            return Task.CompletedTask;
        }
    }

    private sealed class NotifyingChannelSender(string key) : IChannelSender
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _waiters = new(StringComparer.Ordinal);

        public string Key => key;

        public Task WaitForPayloadAsync(string payload) =>
            _waiters.GetOrAdd(payload, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        public Task SendAsync(string payload, CancellationToken cancellationToken)
        {
            _waiters.GetOrAdd(payload, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult();
            return Task.CompletedTask;
        }
    }
}

using System.Collections.Concurrent;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Commit_enqueues_one_signal_even_for_multiple_rows_and_rollback_leaves_zero(bool consumeHere)
    {
        var recordingQueue = new RecordingMessageQueue();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", consumeHere ? "true" : "false");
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

        // 4. Rollback real contra Wolverine/PostgreSQL en una copia sin oyente para poder contar los sobres.
        await using var realQueueHost = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "false"));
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

    [Fact]
    public async Task An_expired_reservation_left_behind_requires_redelivery_instead_of_a_short_wait()
    {
        var channel = $"locked-{Guid.NewGuid():N}"[..24];
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IChannelSender>(_ => new NotifyingChannelSender(channel));
            services.RemoveAll<IMessageQueue>();
            services.AddSingleton<IMessageQueue>(new RecordingMessageQueue());
        }));
        await EnqueuePayloadAsync(host.Services, channel, "interrupted");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var claim = Assert.IsType<OutboxDispatchClaim>(
            (await services.GetRequiredService<IOutboxDispatchService>().ClaimNextAsync([channel], Ct)).Value);
        var row = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages
            .AsNoTracking().SingleAsync(m => m.Id == claim.MessageId, Ct);
        var expiry = row.LeaseExpiresAtUtc!.Value;
        var store = services.GetRequiredService<IOutboxDispatchStore>();
        Assert.Null(await store.FindNextDueAtUtcAsync([channel], expiry.AddSeconds(-1), Ct));
        Assert.Null(await store.FindNextDueAtUtcAsync(["different"], expiry, Ct));
        await Assert.ThrowsAsync<TimeoutException>(() => store.FindNextDueAtUtcAsync([channel], expiry, Ct));
    }

    [Fact]
    public async Task Fresh_scopes_read_the_outbox_row_once_per_claim_and_confirmation()
    {
        var channel = $"fresh-{Guid.NewGuid():N}"[..24];
        var counter = new QueryCounter();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(counter));
            services.AddScoped<IChannelSender>(_ => new NotifyingChannelSender(channel));
            services.RemoveAll<IMessageQueue>();
            services.AddSingleton<IMessageQueue>(new RecordingMessageQueue());
        }));
        await EnqueuePayloadAsync(host.Services, channel, "single-read");
        OutboxDispatchClaim? claim = null;
        await MeasureAsync(async (store, ct) =>
            claim = Assert.IsType<OutboxDispatchClaim>(await store.ClaimNextAsync([channel], ct)));
        await MeasureAsync(async (store, ct) =>
            Assert.Equal(channel, await store.CompleteAsync(claim!.MessageId, claim.LeaseId, OutboxDeliveryReceipt.Accepted(), ct)));

        async Task MeasureAsync(Func<IOutboxDispatchStore, CancellationToken, Task> action)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                // El selector de ID usa ADO.NET. Contamos solo las lecturas EF de la entidad, antes de guardar.
                counter.Target = services.GetRequiredService<ApplicationDbContext>();
                counter.Reset();
                await action(services.GetRequiredService<IOutboxDispatchStore>(), ct);
                Assert.Equal(1, counter.Count);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }
    }

    [Theory]
    [InlineData("complete")]
    [InlineData("release")]
    [InlineData("reclaim")]
    public async Task An_old_tracked_lease_cannot_replace_another_reservation(string action)
    {
        var channel = $"old-{Guid.NewGuid():N}"[..24];
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IChannelSender>();
            services.AddScoped<IChannelSender>(_ => new NotifyingChannelSender(channel));
            services.RemoveAll<IMessageQueue>();
            services.AddScoped<IMessageQueue>(_ => new RecordingMessageQueue());
        }));
        using var client = host.CreateClient();
        await EnqueuePayloadAsync(host.Services, channel, "previous-lease");
        await using var a = host.Services.CreateAsyncScope();
        await using var b = host.Services.CreateAsyncScope();
        var first = a.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
        var second = b.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
        var db = a.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var old = Assert.IsType<OutboxDispatchClaim>((await first.ClaimNextAsync([channel], Ct)).Value);
        var id = old.MessageId;
        var tracked = await db.OutboxMessages.AsTracking().SingleAsync(m => m.Id == id, Ct);
        Assert.True((await second.ReleaseAsync(id, old.LeaseId, Ct)).IsSuccess);
        Assert.Equal(old.LeaseId, tracked.LeaseId);
        var owner = action == "reclaim" ? first : second;
        var next = Assert.IsType<OutboxDispatchClaim>((await owner.ClaimNextAsync([channel], Ct)).Value);
        Assert.Equal(id, next.MessageId);
        Assert.NotEqual(old.LeaseId, next.LeaseId);
        if (action == "complete") await first.CompleteAsync(id, old.LeaseId, OutboxDeliveryReceipt.Accepted(), Ct);
        if (action == "release") await first.ReleaseAsync(id, old.LeaseId, Ct);
        var saved = await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id, Ct);
        Assert.Equal(next.LeaseId, saved.LeaseId);
        Assert.Equal(OutboxStatus.Pending, saved.Status);
        Assert.Equal(1, saved.Attempts);
        Assert.True((await owner.CompleteAsync(id, next.LeaseId, OutboxDeliveryReceipt.Accepted(), Ct)).IsSuccess);
        Assert.Equal(OutboxStatus.Sent, (await db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id, Ct)).Status);
    }

    [Fact]
    public async Task Reserving_persists_a_wakeup_and_an_interrupted_attempt_is_not_sent_twice()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        await using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
        }));
        using var client = host.CreateClient();
        const string channel = OutboxChannel.Email;
        await EnqueuePayloadAsync(host.Services, channel, "only-once");
        await using (var rollback = host.Services.CreateAsyncScope())
        {
            var services = rollback.ServiceProvider;
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                Assert.NotNull(await services.GetRequiredService<IOutboxDispatchStore>().ClaimNextAsync([channel], ct));
                return Result.Failure(Error.Conflict("Test.Rollback", "Rollback."));
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsFailure);
        }
        Assert.Empty(await ScheduledAsync());

        OutboxDispatchClaim claim;
        await using (var first = host.Services.CreateAsyncScope())
        {
            var dispatch = first.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
            claim = Assert.IsType<OutboxDispatchClaim>((await dispatch.ClaimNextAsync([channel], Ct)).Value);
        }
        // Se interrumpe el proceso antes de que el drenaje pueda calcular la próxima fecha.
        var wakeup = Assert.Single(await ScheduledAsync());
        await using var second = host.Services.CreateAsyncScope();
        var db = second.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var reserved = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == claim.MessageId, Ct);
        Assert.NotNull(reserved.LeaseExpiresAtUtc);
        Assert.True(wakeup >= reserved.LeaseExpiresAtUtc);
        clock.SetUtcNow(new DateTimeOffset(wakeup, TimeSpan.Zero));
        var successor = second.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
        Assert.Null((await successor.ClaimNextAsync([channel], Ct)).Value);
        await successor.CompleteAsync(claim.MessageId, claim.LeaseId, OutboxDeliveryReceipt.Accepted(), Ct);
        var settled = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == claim.MessageId, Ct);
        Assert.Equal(OutboxStatus.Uncertain, settled.Status);
        Assert.Equal(OutboxMessage.InterruptedCode, settled.LastErrorCode);
        Assert.Equal(1, settled.Attempts);
        // El oyente sigue apagado. Ni el reclamo sin trabajo ni la confirmación vieja prolongan la cadena.
        Assert.Equal(wakeup, Assert.Single(await ScheduledAsync()));

        async Task<List<DateTime>> ScheduledAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.SqlQuery<DateTime>($"""
                SELECT execution_time AS "Value" FROM messaging.wolverine_queue_outbox_scheduled
                WHERE message_type = 'messaging.drain-outbox'
                UNION ALL
                SELECT execution_time FROM messaging.wolverine_incoming_envelopes
                WHERE message_type = 'messaging.drain-outbox' AND status = 'Scheduled'
                """).ToListAsync(Ct);
        }
    }

    [Theory]
    [InlineData("retry")]
    [InlineData("defer")]
    [InlineData("release")]
    public async Task The_next_attempt_has_its_signal_as_soon_as_the_reservation_is_settled(string outcome)
    {
        var channel = $"attempt-{Guid.NewGuid():N}"[..24];
        var signals = new RecordingMessageQueue();
        var sender = new NotifyingChannelSender(channel);
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IChannelSender>();
            services.AddScoped<IChannelSender>(_ => sender);
            services.RemoveAll<IMessageQueue>();
            services.AddScoped<IMessageQueue>(_ => signals);
        }));
        using var client = host.CreateClient();
        await EnqueuePayloadAsync(host.Services, channel, "retry-once");
        await using var scope = host.Services.CreateAsyncScope();
        var dispatch = scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
        var claim = Assert.IsType<OutboxDispatchClaim>((await dispatch.ClaimNextAsync([channel], Ct)).Value);
        Assert.Single(signals.DelayedSignals);
        Assert.Equal(1, signals.ImmediateDrainSignals);

        if (outcome == "release")
        {
            Assert.True((await dispatch.ReleaseAsync(claim.MessageId, claim.LeaseId, Ct)).IsSuccess);
            Assert.Equal(2, signals.ImmediateDrainSignals);
            return;
        }

        var receipt = outcome == "retry"
            ? OutboxDeliveryReceipt.Rejected("Test.Transient", retryable: true)
            : OutboxDeliveryReceipt.Deferred("Test.Defer", deferDelay: TimeSpan.FromMinutes(1));
        Assert.True((await dispatch.CompleteAsync(claim.MessageId, claim.LeaseId, receipt, Ct)).IsSuccess);
        // La confirmación ya dejó el próximo intento, incluso si el proceso muere antes de terminar el pase.
        Assert.Equal(2, signals.DelayedSignals.Count);
        Assert.InRange(signals.DelayedSignals[1], TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1));
        await host.Services.GetRequiredService<IOutboxDrain>().DrainAsync(Ct);
        Assert.Equal(2, signals.DelayedSignals.Count);
        Assert.False(sender.WaitForPayloadAsync("retry-once").IsCompleted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_wakeup_reconciles_interrupted_reservations_across_multiple_pages(bool lockOne)
    {
        var sender = new NotifyingChannelSender($"page-{Guid.NewGuid():N}"[..24]);
        var signals = new RecordingMessageQueue();
        var clock = new FakeTimeProvider(factory.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:BatchSize", "2");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddSingleton<IChannelSender>(sender);
                services.AddSingleton<IMessageQueue>(signals);
                services.AddSingleton<TimeProvider>(clock);
            });
        });
        for (var index = 0; index < 5; index++)
        {
            await EnqueuePayloadAsync(host.Services, sender.Key, $"page-{index}", enqueueSignal: false);
            await using var scope = host.Services.CreateAsyncScope();
            var dispatch = scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
            Assert.NotNull((await dispatch.ClaimNextAsync([sender.Key], Ct)).Value);
        }
        Assert.Equal(5, signals.DelayedSignals.Count);
        clock.Advance(signals.DelayedSignals.Max() + TimeSpan.FromSeconds(1));

        var drain = host.Services.GetRequiredService<IOutboxDrain>();
        if (lockOne)
        {
            await using var db = new NpgsqlConnection(factory.AdminConnectionString);
            await db.OpenAsync(Ct);
            await using var tx = await db.BeginTransactionAsync(Ct);
            await using var hold = new NpgsqlCommand("""
                SELECT "Id" FROM platform."OutboxMessages" WHERE "Channel"=$1 ORDER BY "Id" LIMIT 1 FOR UPDATE
                """, db, tx);
            hold.Parameters.AddWithValue(sender.Key);
            Assert.IsType<Guid>(await hold.ExecuteScalarAsync(Ct));
            await Assert.ThrowsAsync<TimeoutException>(() => drain.DrainAsync(Ct));
            await using var settled = new NpgsqlCommand("""
                SELECT count(*) FROM platform."OutboxMessages" WHERE "Channel"=$1 AND "Status"='Uncertain'
                """, db, tx);
            settled.Parameters.AddWithValue(sender.Key);
            Assert.Equal(4L, await settled.ExecuteScalarAsync(Ct));
            await tx.RollbackAsync(Ct);
        }
        await drain.DrainAsync(Ct);

        await using var check = host.Services.CreateAsyncScope();
        var rows = await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(row => row.Channel == sender.Key).ToListAsync(Ct);
        Assert.Equal(5, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Equal(OutboxStatus.Uncertain, row.Status);
            Assert.Equal(OutboxMessage.InterruptedCode, row.LastErrorCode);
            Assert.Null(row.LeaseId);
            Assert.Equal(1, row.Attempts);
        });
        Assert.Equal(0, signals.ImmediateDrainSignals);
        Assert.Equal(5, signals.DelayedSignals.Count);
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

        // La API que escribe tiene el consumo local apagado. La otra ya está escuchando, sin otro arranque ni rescate.
        var local = new NotifyingChannelSender(isolatedChannel);
        await using var producer = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "false");
            builder.ConfigureTestServices(services => services.AddScoped<IChannelSender>(_ => local));
        });
        using var producerClient = producer.CreateClient();

        // Calienta la conexión LISTEN/NOTIFY y la generación dinámica del adaptador de Wolverine antes de medir.
        var warmupWaiter = sender.WaitForPayloadAsync("warmup-payload");
        await EnqueuePayloadAsync(producer.Services, isolatedChannel, "warmup-payload");
        await warmupWaiter.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        var measuredPayload = $"fast-email-{Guid.NewGuid():N}";
        var deliveryWaiter = sender.WaitForPayloadAsync(measuredPayload);
        var stopwatch = Stopwatch.StartNew();

        await EnqueuePayloadAsync(producer.Services, isolatedChannel, measuredPayload);
        // Lo que se prueba es que sale por la señal y no por la consulta de respaldo (30 s). Localmente tarda menos de 1 s;
        // el tope de 5 s deja margen a un runner cargado del CI, donde 1 s fallaba sin que la señal faltara (13/12).
        await deliveryWaiter.WaitAsync(SignalBound, Ct);
        stopwatch.Stop();
        Assert.False(local.WaitForPayloadAsync(measuredPayload).IsCompleted);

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

    internal static async Task EnqueuePayloadAsync(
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
            : ActivatorUtilities.CreateInstance<UnitOfWork>(scope.ServiceProvider, new Lazy<IMessageQueue?>(() => null));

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

    internal sealed class NotifyingChannelSender(string key) : IChannelSender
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

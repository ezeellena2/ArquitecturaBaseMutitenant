using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed class DispatchTransportTests
{
    [Fact]
    public async Task Ownership_drains_pending_signals_wake_the_publisher_and_deferred_deliveries_keep_the_same_identity()
    {
        var ct = TestContext.Current.CancellationToken;
        // El ensayo crea su propio broker y asigna el origen después de iniciar PostgreSQL.
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = new ContainerBuilder("rabbitmq:4.4")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "dispatch")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", secret)
            .WithPortBinding(5672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete")).Build();
        await broker.StartAsync(ct);
        var factory = new ConnectionFactory
        {
            HostName = broker.Hostname,
            Port = broker.GetMappedPublicPort(5672),
            UserName = "dispatch",
            Password = secret,
            AutomaticRecoveryEnabled = false
        };
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var metrics = new DispatchMetrics(services.GetRequiredService<IMeterFactory>());
        await using var db = new NpgsqlConnection(app.AdminConnectionString);
        await db.OpenAsync(ct);
        var lineage = (Guid)(await ScalarAsync(db, "INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local') RETURNING lineage_id", ct))!;
        var initial = await EmitAsync(db, "work", ct);
        var missing = await EmitAsync(db, "absent", ct);

        await using var conn = await factory.CreateConnectionAsync(ct);
        await using var channel = await conn.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await channel.QueueDeclareAsync("dispatch.work", true, false, false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        var settings = new NpgsqlConnectionStringBuilder(app.AdminConnectionString) { KeepAlive = 1 };
        await using var proxy = new DispatchSignalProxy(settings.Host!, settings.Port);
        settings.Host = "127.0.0.1";
        settings.Port = proxy.Port;
        var publisher = new DispatchPublisher(settings.ConnectionString, "local", factory, TimeProvider.System, metrics);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(TimeSpan.FromSeconds(90));
        var publishing = publisher.RunAsync(stop.Token);
        try
        {
            await VerifyFirstBatchAsync(db, channel, initial, missing, lineage, stop.Token);
            await VerifyIdleAndReconnectAsync(db, proxy, channel, stop.Token);
            await VerifySaturationAsync(db, channel, stop.Token);
            await VerifyConsumerAsync(db, factory, lineage, metrics, stop.Token);
            await VerifyParallelismAsync(db, channel, factory, metrics, stop.Token);
            await VerifyFilesAsync(app, channel, factory, metrics, stop.Token);
            await VerifyLostQueueAsync(channel, factory, metrics, stop.Token);
        }
        finally
        {
            await stop.CancelAsync();
            await publishing;
        }
    }

    private static async Task VerifyFirstBatchAsync(NpgsqlConnection db, IChannel channel, Guid initial, Guid missing, Guid lineage, CancellationToken ct)
    {
        // Solo la prueba observa PostgreSQL. El publicador no consulta cuando ya no quedan eventos.
        while (await ScalarAsync(db, "SELECT sum(attempts) >= 2 FROM dispatch.dispatch_events", ct) is not true)
            await Task.Delay(50, ct);
        var message = await channel.BasicGetAsync("dispatch.work", false, ct);
        Assert.NotNull(message);
        Assert.Equal(initial.ToByteArray(), message.Body.ToArray());
        Assert.Equal(initial.ToString("D"), message.BasicProperties.MessageId);
        Assert.Equal("example.signal", message.BasicProperties.Type);
        Assert.True(message.BasicProperties.Persistent);
        Assert.Equal(lineage.ToString("D"), Encoding.UTF8.GetString(Assert.IsType<byte[]>(message.BasicProperties.Headers!["lineage"])));
        await channel.BasicAckAsync(message.DeliveryTag, false, ct);
        Assert.Equal(initial, await ScalarAsync(db, "SELECT event_id FROM dispatch.dispatch_events WHERE published_by = 1", ct));
        Assert.Equal(missing, await ScalarAsync(db, "SELECT event_id FROM dispatch.dispatch_events WHERE NOT quarantined AND retry_at IS NOT NULL", ct));
        await ScalarAsync(db, "UPDATE dispatch.dispatch_events SET quarantined = true, retry_at = NULL WHERE queue = 'absent'", ct);
    }

    private static async Task VerifyIdleAndReconnectAsync(NpgsqlConnection db, DispatchSignalProxy proxy, IChannel channel, CancellationToken ct)
    {
        await using var activity = new NpgsqlCommand("""
            SELECT query_start FROM pg_stat_activity
            WHERE datname = @database AND usename = current_user AND application_name = 'dispatch-listener'
            """, db);
        activity.Parameters.AddWithValue("database", db.Database);
        await Task.Delay(100, ct);
        var lastQuery = await activity.ExecuteScalarAsync(ct);
        Assert.NotNull(lastQuery);
        await Task.Delay(1400, ct);
        Assert.Equal(lastQuery, await activity.ExecuteScalarAsync(ct));

        proxy.Freeze();
        var silent = await EmitAsync(db, "work", ct);
        while (await ScalarAsync(db, "SELECT generation > 1 FROM dispatch.dispatch_owner WHERE origin = 'local'", ct) is not true)
            await Task.Delay(50, ct);
        while (await ScalarAsync(db, "SELECT count(*) > 0 FROM dispatch.dispatch_events WHERE published_by > 1", ct) is not true)
            await Task.Delay(50, ct);
        var message = await channel.BasicGetAsync("dispatch.work", true, ct);
        Assert.NotNull(message);
        Assert.Equal(silent.ToByteArray(), message.Body.ToArray());
    }

    private static async Task VerifySaturationAsync(NpgsqlConnection db, IChannel channel, CancellationToken ct)
    {
        const string name = "dispatch.full";
        await channel.QueueDeclareAsync(name, true, false, false, new Dictionary<string, object?>
        {
            ["x-queue-type"] = "quorum",
            ["x-max-length"] = 1,
            ["x-overflow"] = "reject-publish"
        }, cancellationToken: ct);
        var full = false;
        for (var i = 0; i < 10 && !full; i++)
        {
            try
            {
                await channel.BasicPublishAsync(string.Empty, name, true, new BasicProperties { Persistent = true },
                    Guid.NewGuid().ToByteArray(), ct);
            }
            catch (RabbitMQ.Client.Exceptions.PublishException failure) when (!failure.IsReturn)
            {
                full = true;
            }
        }
        Assert.True(full);
        var pending = await EmitAsync(db, "full", ct);
        // Con la misma cola saturada, el quinto rechazo tampoco debe convertirse en cuarentena.
        await ScalarAsync(db, """
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,attempts)
            VALUES(gen_random_uuid(),'local',gen_random_uuid(),1,'example.signal',1,'full',decode('01','hex'),4)
            """, ct);
        while (await ScalarAsync(db, "SELECT sum(attempts) >= 6 FROM dispatch.dispatch_events WHERE queue = 'full'", ct) is not true)
            await Task.Delay(50, ct);
        Assert.True(await ScalarAsync(db, """
            SELECT count(*) = 2 FROM dispatch.dispatch_events WHERE queue = 'full' AND NOT quarantined AND retry_at IS NOT NULL
            """, ct) is true);
        await channel.QueuePurgeAsync(name, ct);
        while (await ScalarAsync(db, "SELECT bool_or(published_at IS NOT NULL) FROM dispatch.dispatch_events WHERE queue = 'full'", ct) is not true)
            await Task.Delay(50, ct);
        var message = await channel.BasicGetAsync(name, true, ct);
        Assert.NotNull(message);
        Assert.Equal(pending.ToByteArray(), message.Body.ToArray());
    }

    private static async Task VerifyParallelismAsync(NpgsqlConnection db, IChannel channel, ConnectionFactory factory, DispatchMetrics metrics, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var allStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = 0;
        var entered = 0;
        var consumer = new DispatchSubscription(factory, metrics, TimeProvider.System);
        await channel.QueueDeclareAsync("dispatch.parallel", true, false, false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        var consuming = consumer.RunAsync("local", "parallel", 4, async (_, _, _, _, _, token) =>
        {
            if (Interlocked.Increment(ref entered) == 4) allStarted.TrySetResult();
            await finish.Task.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            Interlocked.Increment(ref completed);
            return new DispatchDecision(DispatchAction.Ack);
        }, stop.Token);
        try
        {
            for (var i = 0; i < 4; i++) await EmitAsync(db, "parallel", ct);
            await allStarted.Task.WaitAsync(ct);
        }
        finally
        {
            await stop.CancelAsync();
            finish.TrySetResult();
            await consuming;
        }
        Assert.Equal(4, completed);
        Assert.Null(await channel.BasicGetAsync("dispatch.parallel", true, ct));
    }

    private static async Task VerifyConsumerAsync(NpgsqlConnection db, ConnectionFactory factory, Guid lineage, DispatchMetrics metrics, CancellationToken ct)
    {
        var arrived = new TaskCompletionSource<Guid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deliveries = 0;
        var consumer = new DispatchSubscription(factory, metrics, TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var consuming = consumer.RunAsync("local", "work", 4, (origin, source, queue, id, contract, _) =>
        {
            if (origin != "local" || source != lineage || queue != "work" || contract != "example.signal")
                throw new InvalidOperationException("Wrong route.");
            if (Interlocked.Increment(ref deliveries) == 1)
                return Task.FromResult(new DispatchDecision(DispatchAction.Defer, TimeProvider.System.GetUtcNow().AddSeconds(1)));
            arrived.TrySetResult(id);
            return Task.FromResult(new DispatchDecision(DispatchAction.Ack));
        }, stop.Token);
        try
        {
            var next = await EmitAsync(db, "work", ct);
            Assert.Equal(next, await arrived.Task.WaitAsync(ct));
            Assert.Equal(2, deliveries);
        }
        finally
        {
            await stop.CancelAsync();
            await consuming;
        }
    }

    // RabbitMQ perdió la cola y alguien la volvió a crear vacía: al suscribirse de nuevo avisa, para que se revise en los datos qué faltó.
    private static async Task VerifyLostQueueAsync(IChannel channel, ConnectionFactory factory, DispatchMetrics metrics, CancellationToken ct)
    {
        const string name = "dispatch.lost";
        var resumed = 0;
        var deliveries = 0;
        var consumer = new DispatchSubscription(factory, metrics, TimeProvider.System, resumed: () => Interlocked.Increment(ref resumed));
        await DeclareAsync();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // La primera entrega de cada mensaje falla, como con la base caída: esta copia suelta el canal y se vuelve a suscribir sola.
        var consuming = consumer.RunAsync("local", "lost", 1, (_, _, _, _, _, _) => Interlocked.Increment(ref deliveries) % 2 == 1
            ? Task.FromException<DispatchDecision>(new NpgsqlException("down", new IOException()))
            : Task.FromResult(new DispatchDecision(DispatchAction.Ack)), stop.Token);
        try
        {
            await ConsumersAsync();
            // La cola siguió como estaba: no hay nada que recuperar.
            await FailOnceAsync();
            Assert.Equal(0, Volatile.Read(ref resumed));
            await channel.QueueDeleteAsync(name, cancellationToken: ct);
            await DeclareAsync();
            await ConsumersAsync();
            while (Volatile.Read(ref resumed) == 0) await Task.Delay(50, ct);
            // El corte ya se atendió: otra falla de esta copia no lo vuelve a contar.
            await FailOnceAsync();
            Assert.Equal(1, Volatile.Read(ref resumed));
        }
        finally
        {
            await stop.CancelAsync();
            await consuming;
        }

        Task DeclareAsync() => channel.QueueDeclareAsync(name, true, false, false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);

        async Task ConsumersAsync()
        {
            while (await channel.ConsumerCountAsync(name, ct) == 0) await Task.Delay(50, ct);
        }

        async Task FailOnceAsync()
        {
            var expected = Volatile.Read(ref deliveries) + 2;
            await new DispatchWire(Guid.CreateVersion7(), Guid.CreateVersion7(), "example.signal", "lost").PublishAsync(channel, null, ct);
            while (Volatile.Read(ref deliveries) < expected) await Task.Delay(50, ct);
            await ConsumersAsync();
        }
    }

    private static async Task VerifyFilesAsync(ApiFactory app, IChannel channel, ConnectionFactory factory,
        DispatchMetrics metrics, CancellationToken ct)
    {
        await channel.QueueDeclareAsync("dispatch.files", true, false, false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        await using var source = NpgsqlDataSource.Create(app.AdminConnectionString);
        var receiver = new DispatchReceiver(source,
            new DispatchMessageReader(app.Services.GetRequiredService<QueuedMessageCatalog>()),
            app.Services.GetRequiredService<QueuedMessageRunner>(), TimeProvider.System,
            app.Services.GetRequiredService<IOptions<QueueOptions>>());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var consumer = new DispatchSubscription(factory, metrics, TimeProvider.System);
        var consuming = consumer.RunAsync("local", "files", 2, receiver.ReceiveAsync, stop.Token);
        try
        {
            var id = Guid.NewGuid();
            await using var emit = source.CreateCommand("""
                INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload)
                VALUES($1,'local',$1,1,'files.delete-stored-files',1,'files',$2)
                """);
            emit.Parameters.AddWithValue(id);
            emit.Parameters.AddWithValue(JsonSerializer.SerializeToUtf8Bytes(new DeleteStoredFiles(null, [])));
            await emit.ExecuteNonQueryAsync(ct);
            await using var state = source.CreateCommand("""
                SELECT status || ':' || attempts FROM dispatch.dispatch_effects
                WHERE origin='local' AND effect_key=$1 AND revision=1
                """);
            state.Parameters.AddWithValue(id);
            while (await state.ExecuteScalarAsync(ct) is not string status || status.StartsWith("sending:", StringComparison.Ordinal))
                await Task.Delay(50, ct);
            Assert.Equal("done:1", await state.ExecuteScalarAsync(ct));
        }
        finally
        {
            await stop.CancelAsync();
            await consuming;
        }
    }

    private static async Task<Guid> EmitAsync(NpgsqlConnection db, string queue, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload)
            VALUES(gen_random_uuid(),'local',gen_random_uuid(),1,'example.signal',1,$1,decode('abcdef','hex'))
            RETURNING event_id
            """, db);
        command.Parameters.AddWithValue(queue);
        return (Guid)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection db, string statement, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(statement, db);
        return await command.ExecuteScalarAsync(ct);
    }
}

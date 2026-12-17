using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed class DispatchHandoverTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Standby_waits_for_the_owner_and_drains_an_existing_event_once_without_another_signal()
    {
        var ct = TestContext.Current.CancellationToken;
        const string user = "handover";
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = new ContainerBuilder("rabbitmq:4.4")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", user)
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", password)
            .WithPortBinding(5672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete")).Build();
        await broker.StartAsync(ct);
        var brokerFactory = new ConnectionFactory
        {
            AutomaticRecoveryEnabled = false,
            UserName = user,
            Password = password,
            HostName = broker.Hostname,
            Port = broker.GetMappedPublicPort(5672)
        };
        await using var connection = await brokerFactory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.QueueDeclareAsync("dispatch.work", true, false, false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using var setup = db.CreateCommand("INSERT INTO dispatch.dispatch_owner(origin) VALUES ('handover')");
        await setup.ExecuteNonQueryAsync(ct);
        var id = await TransferAsync(db, brokerFactory, ct);
        // Ambos publicadores ya se detuvieron. La cola y el historial deben coincidir por ID.
        var pointer = await channel.BasicGetAsync("dispatch.work", true, ct);
        Assert.NotNull(pointer);
        Assert.Equal(id.ToByteArray(), pointer.Body.ToArray());
        Assert.Null(await channel.BasicGetAsync("dispatch.work", true, ct));
        await using var check = db.CreateCommand("""
            SELECT e.event_id FROM dispatch.dispatch_events e JOIN dispatch.dispatch_owner o USING (origin)
            WHERE o.origin='handover' AND o.generation=1 AND e.published_by=1 AND e.attempts=1
            """);
        Assert.Equal(id, await check.ExecuteScalarAsync(ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_five_confirms_a_cut_or_shutdown_persists_the_prefix_before_handover(bool disconnect)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        var ct = limit.Token;
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = new ContainerBuilder("rabbitmq:4.4")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "sender")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", password)
            .WithPortBinding(5672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete")).Build();
        await broker.StartAsync(ct);
        ConnectionFactory Client(string host, int port) => new()
        {
            AutomaticRecoveryEnabled = false,
            UserName = "sender",
            Password = password,
            HostName = host,
            Port = port
        };
        var direct = Client(broker.Hostname, broker.GetMappedPublicPort(5672));
        await using var link = new DispatchSignalProxy(direct.HostName, direct.Port);
        await using var connection = await direct.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await channel.QueueDeclareAsync("dispatch.work", true, false, false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        var origin = disconnect ? "cut" : "shutdown";
        await using var setup = db.CreateCommand("""
            WITH created AS (INSERT INTO dispatch.dispatch_owner(origin) VALUES ($1) RETURNING origin)
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload)
            SELECT gen_random_uuid(),origin,gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex')
            FROM created CROSS JOIN generate_series(1,10)
            """);
        setup.Parameters.AddWithValue(origin);
        await setup.ExecuteNonQueryAsync(ct);
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var metrics = new DispatchMetrics(services.GetRequiredService<IMeterFactory>());
        var confirms = 0;
        using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var offline = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var meter = new MeterListener();
        meter.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument == metrics.Confirmed || instrument == metrics.Offline) listener.EnableMeasurementEvents(instrument);
        };
        meter.SetMeasurementEventCallback<long>((instrument, _, _, _) =>
        {
            if (instrument == metrics.Confirmed && Interlocked.Increment(ref confirms) == 5)
            {
                if (disconnect) link.Disconnect();
                else first.Cancel();
            }
            if (instrument == metrics.Offline) offline.TrySetResult();
        });
        meter.Start();
        var publisher = new DispatchPublisher(app.AdminConnectionString, origin, Client("127.0.0.1", link.Port),
            TimeProvider.System, metrics).RunAsync(first.Token);
        try
        {
            if (disconnect) await offline.Task.WaitAsync(ct);
            else await publisher.WaitAsync(ct);
            await using var count = db.CreateCommand("""
                SELECT count(*) FROM dispatch.dispatch_events WHERE origin=$1 AND published_by=1 AND published_at IS NOT NULL
                """);
            count.Parameters.AddWithValue(origin);
            Assert.Equal(5L, await count.ExecuteScalarAsync(ct));
            await using var untouched = db.CreateCommand("""
                SELECT count(*) FROM dispatch.dispatch_events WHERE origin=$1 AND published_at IS NULL AND attempts=0
                """);
            untouched.Parameters.AddWithValue(origin);
            Assert.InRange(Assert.IsType<long>(await untouched.ExecuteScalarAsync(ct)), 4L, 5L);
        }
        finally
        {
            await first.CancelAsync();
            await publisher;
        }
        using var next = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var takeover = new DispatchPublisher(app.AdminConnectionString, origin, direct, TimeProvider.System, metrics)
            .RunAsync(next.Token);
        try
        {
            // El primer envío sin confirmar puede tener un reintento fechado y tomar una página aparte.
            await WaitForAsync(db, """
                SELECT count(*)=10 AND count(*) FILTER (WHERE published_by=1)=5
                    AND count(*) FILTER (WHERE published_by>1)=5
                FROM dispatch.dispatch_events WHERE origin=$1 AND published_at IS NOT NULL
                """, ct, origin);
        }
        finally
        {
            await next.CancelAsync();
            await takeover;
        }
        var ids = new HashSet<Guid>();
        while (await channel.BasicGetAsync("dispatch.work", true, ct) is { } message)
            Assert.True(ids.Add(new Guid(message.Body.Span)));
        Assert.Equal(10, ids.Count);
        Assert.Equal(10, confirms);
    }

    private async Task<Guid> TransferAsync(NpgsqlDataSource db, ConnectionFactory broker, CancellationToken ct)
    {
        using var lifespan = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lifespan.CancelAfter(TimeSpan.FromSeconds(40));
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var metrics = new DispatchMetrics(services.GetRequiredService<IMeterFactory>());
        var owner = new DispatchPublisher(app.AdminConnectionString, "handover", broker, TimeProvider.System, metrics);
        var standby = new DispatchPublisher(app.AdminConnectionString, "handover", broker, TimeProvider.System, metrics);
        var active = owner.RunAsync(lifespan.Token);
        var waiting = standby.RunAsync(lifespan.Token);
        try
        {
            await VerifyIdleAsync(db, lifespan.Token);
            // Frenar al ganador antes de confirmar su generación y dejar al otro esperando la misma página.
            await using var gate = await db.OpenConnectionAsync(lifespan.Token);
            await using var transaction = await gate.BeginTransactionAsync(lifespan.Token);
            // El INSERT del evento necesita KEY SHARE por su FK y tiene que poder confirmar.
            await using var hold = new NpgsqlCommand("SELECT FROM dispatch.dispatch_owner WHERE origin='handover' FOR NO KEY UPDATE", gate);
            await hold.ExecuteNonQueryAsync(lifespan.Token);
            await using var emit = db.CreateCommand("""
                INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload)
                VALUES(gen_random_uuid(),'handover',gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex'))
                RETURNING event_id
                """);
            var id = (Guid)(await emit.ExecuteScalarAsync(lifespan.Token))!;
            await InterruptOwnerAsync(db, gate, lifespan.Token);
            await transaction.RollbackAsync(lifespan.Token);
            await WaitForAsync(db, "SELECT published_at IS NOT NULL FROM dispatch.dispatch_events WHERE origin='handover'", lifespan.Token);
            await VerifyIdleAsync(db, lifespan.Token, createIndex: false);
            return id;
        }
        finally
        {
            await lifespan.CancelAsync();
            await Task.WhenAll(active, waiting);
        }
    }

    private static async Task InterruptOwnerAsync(NpgsqlDataSource db, NpgsqlConnection gate, CancellationToken ct)
    {
        // Solo cortar la sesión de esta base de prueba bloqueada directamente por nuestra transacción.
        const string blocked = """
            FROM pg_stat_activity s JOIN pg_stat_activity o ON o.pid = ANY(pg_blocking_pids(s.pid))
            WHERE s.datname=current_database() AND o.datname=s.datname AND s.usename=current_user AND o.usename=s.usename
              AND s.application_name='dispatch-listener' AND o.application_name=s.application_name
              AND s.wait_event='advisory' AND $1=ANY(pg_blocking_pids(o.pid))
            """;
        await using var check = db.CreateCommand("SELECT o.pid " + blocked);
        check.Parameters.AddWithValue(gate.ProcessID);
        while (await check.ExecuteScalarAsync(ct) is null) await Task.Delay(50, ct);
        await using var stop = db.CreateCommand("SELECT pg_terminate_backend(o.pid, 3000) " + blocked);
        stop.Parameters.AddWithValue(gate.ProcessID);
        Assert.Equal(true, await stop.ExecuteScalarAsync(ct));
    }

    private static async Task VerifyIdleAsync(NpgsqlDataSource db, CancellationToken ct, bool createIndex = true)
    {
        const string idle = """
            FROM pg_stat_activity
            WHERE datname=current_database() AND usename=current_user AND application_name='dispatch-listener'
              AND state='idle' AND backend_xmin IS NULL AND xact_start IS NULL AND query LIKE '%min(retry_at)%'
            """;
        await WaitForAsync(db, "SELECT count(*)=2 " + idle, ct);
        await using var observed = db.CreateCommand("SELECT string_agg(pid::text || query_start::text, ',' ORDER BY pid) " + idle);
        var since = await observed.ExecuteScalarAsync(ct);
        Assert.NotNull(since);
        if (createIndex) await CreateConcurrentIndexAsync(db, ct);
        await using var recovery = db.CreateCommand("SELECT pg_try_advisory_xact_lock(hashtextextended('dispatch-online:handover',0))");
        Assert.Equal(false, await recovery.ExecuteScalarAsync(ct));
        await Task.Delay(350, ct);
        Assert.Equal(since, await observed.ExecuteScalarAsync(ct));
    }

    private static async Task CreateConcurrentIndexAsync(NpgsqlDataSource db, CancellationToken ct)
    {
        await using var create = db.CreateCommand("""
            CREATE INDEX CONCURRENTLY ix_handover_sample ON dispatch.dispatch_events(event_id)
            WHERE origin='handover' AND published_at IS NULL
            """);
        create.CommandTimeout = 5;
        await create.ExecuteNonQueryAsync(ct);
        await using var check = db.CreateCommand("""
            SELECT indisvalid FROM pg_index WHERE indexrelid='dispatch.ix_handover_sample'::regclass
            """);
        Assert.Equal(true, await check.ExecuteScalarAsync(ct));
    }

    private static async Task WaitForAsync(NpgsqlDataSource db, string sql, CancellationToken ct, string? origin = null)
    {
        await using var check = db.CreateCommand(sql);
        if (origin is not null) check.Parameters.AddWithValue(origin);
        while (await check.ExecuteScalarAsync(ct) is not true) await Task.Delay(50, ct);
    }
}

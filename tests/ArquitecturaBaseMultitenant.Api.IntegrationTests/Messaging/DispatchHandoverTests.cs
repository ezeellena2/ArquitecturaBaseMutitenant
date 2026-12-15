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
            WHERE o.origin='handover' AND o.generation=2 AND e.published_by=2 AND e.attempts=1
            """);
        Assert.Equal(id, await check.ExecuteScalarAsync(ct));
    }

    private async Task<Guid> TransferAsync(NpgsqlDataSource db, ConnectionFactory broker, CancellationToken ct)
    {
        using var lifespan = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lifespan.CancelAfter(TimeSpan.FromSeconds(40));
        using var first = CancellationTokenSource.CreateLinkedTokenSource(lifespan.Token);
        var settings = new NpgsqlConnectionStringBuilder(app.AdminConnectionString) { KeepAlive = 30 };
        await using var link = new DispatchSignalProxy(settings.Host!, settings.Port);
        settings.Host = "127.0.0.1";
        settings.Port = link.Port;
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var metrics = new DispatchMetrics(services.GetRequiredService<IMeterFactory>());
        var owner = new DispatchPublisher(settings.ConnectionString, "handover", broker, TimeProvider.System, metrics);
        var standby = new DispatchPublisher(app.AdminConnectionString, "handover", broker, TimeProvider.System, metrics);
        var active = owner.RunAsync(first.Token);
        var waiting = Task.CompletedTask;
        try
        {
            await WaitForAsync(db, """
                SELECT EXISTS(SELECT FROM pg_stat_activity WHERE datname=current_database() AND usename=current_user
                    AND application_name='dispatch-listener' AND state='idle' AND query LIKE '%min(retry_at)%')
                """, lifespan.Token);
            waiting = standby.RunAsync(lifespan.Token);
            await VerifyBlockedAsync(db, lifespan.Token);

            // El titular no ve el aviso y el suplente todavía no está suscripto. La fila se confirma antes del relevo.
            link.Freeze();
            await using var emit = db.CreateCommand("""
                INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload)
                VALUES(gen_random_uuid(),'handover',gen_random_uuid(),1,'example.signal',1,'work',decode('01','hex'))
                RETURNING event_id
                """);
            var id = (Guid)(await emit.ExecuteScalarAsync(lifespan.Token))!;
            await using var pending = db.CreateCommand("""
                SELECT e.event_id FROM dispatch.dispatch_events e JOIN dispatch.dispatch_owner o USING (origin)
                WHERE e.origin='handover' AND o.generation=1 AND e.attempts=0 AND e.published_at IS NULL
                """);
            Assert.Equal(id, await pending.ExecuteScalarAsync(lifespan.Token));
            await first.CancelAsync();
            await active;
            await WaitForAsync(db, "SELECT published_at IS NOT NULL FROM dispatch.dispatch_events WHERE origin='handover'", lifespan.Token);
            return id;
        }
        finally
        {
            await lifespan.CancelAsync();
            await Task.WhenAll(active, waiting);
        }
    }

    private static async Task VerifyBlockedAsync(NpgsqlDataSource db, CancellationToken ct)
    {
        const string blocked = """
            FROM pg_stat_activity s JOIN pg_stat_activity o ON o.pid = ANY(pg_blocking_pids(s.pid))
            WHERE s.datname=current_database() AND s.usename=current_user AND s.application_name='dispatch-listener'
              AND o.application_name=s.application_name AND s.wait_event='advisory' AND o.state='idle'
            """;
        await WaitForAsync(db, "SELECT EXISTS(SELECT " + blocked + ")", ct);
        await using var observed = db.CreateCommand("SELECT s.query_start " + blocked);
        var since = await observed.ExecuteScalarAsync(ct);
        Assert.NotNull(since);
        await Task.Delay(350, ct);
        Assert.Equal(since, await observed.ExecuteScalarAsync(ct));
    }

    private static async Task WaitForAsync(NpgsqlDataSource db, string sql, CancellationToken ct)
    {
        await using var check = db.CreateCommand(sql);
        while (await check.ExecuteScalarAsync(ct) is not true) await Task.Delay(50, ct);
    }
}

using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    // Laboratorio explícito. Solo hay avisos de reservas, sin altas, reintentos ni llamadas al proveedor en la muestra.
    [Fact(Explicit = true)]
    public async Task Measure_outbox_lease_wakeups_after_acceptance_and_interruption()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(9));
        var ct = timeout.Token;
        await using var app = ApiFactory.WithStatementStatistics();
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using var stats = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString)
        {
            Database = app.DatabaseName,
        }.ConnectionString);
        await using var setup = stats.CreateCommand("CREATE EXTENSION pg_stat_statements");
        await setup.ExecuteNonQueryAsync(ct);
        await InstallOriginAsync(admin, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await DeclareQueuesAsync(channel, ["outbox"], ct);
        await using var activate = admin.CreateCommand("""
            UPDATE dispatch.routes SET rabbit=true, origin='local', generation=2 WHERE family='outbox'
            """);
        Assert.Equal(1, await activate.ExecuteNonQueryAsync(ct));
        var sender = new LeaseProbeSender();
        await using var consumer = app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.UseSetting("FileDispatch:Enabled", "true");
            builder.UseSetting("FileDispatch:Origin", "local");
            builder.UseSetting("FileDispatch:AdditionalQueues", "outbox");
            builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
            builder.UseSetting("ConnectionStrings:file-publisher", publisher);
            builder.UseSetting("ConnectionStrings:file-receiver", receiver);
            builder.ConfigureTestServices(services =>
            {
                ApiFactory.RemoveNonWolverineHostedServices(services);
                services.AddHostedService<FileDispatchHost>();
                services.AddSingleton<IChannelSender>(sender);
            });
        });
        using var client = consumer.CreateClient();
        const int size = 120;
        var interrupted = new List<OutboxDispatchClaim>();
        for (var index = 0; index < 2 * size; index++)
            await OutboxDrainSignalTests.EnqueuePayloadAsync(consumer.Services, sender.Key, $"item-{index}", enqueueSignal: false);

        await ResetAsync();
        var direct = await ProduceAsync(false, 0);
        Assert.Equal(size, direct);
        await ReportAsync("individual / producción");
        await Task.Delay(TimeSpan.FromSeconds(10), ct);
        await ResetAsync();
        var combined = await ProduceAsync(true, direct);
        TestContext.Current.TestOutputHelper?.WriteLine($"avisos individuales={direct} agrupados={combined}");
        Assert.InRange(combined, 1, size - 1);
        await ReportAsync("agrupado / producción");
        await ResetAsync();
        await Task.Delay(TimeSpan.FromSeconds(30), ct);
        await ReportAsync("reposo 30 s");
        await using var remaining = admin.CreateCommand("""
            SELECT min(delivery_at)-clock_timestamp() FROM dispatch.dispatch_events
            """);
        var wait = Assert.IsType<TimeSpan>(await remaining.ExecuteScalarAsync(ct));
        Assert.True(wait > TimeSpan.Zero);
        await Task.Delay(wait - TimeSpan.FromSeconds(2), ct);
        await ResetAsync();
        await FinishAsync(direct, "individual", 3);
        await ResetAsync();
        await FinishAsync(direct + combined, "agrupado", 6);
        foreach (var claim in interrupted)
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>()
                .CompleteAsync(claim.MessageId, claim.LeaseId, OutboxDeliveryReceipt.Accepted(), ct);
        }
        await VerifyAsync(6);

        async Task<int> ProduceAsync(bool group, int previous)
        {
            var window = new LeaseProbeWindow();
            await using var producer = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                if (group)
                    services.AddScoped(sp => new Lazy<IMessageQueue?>(() => new LeaseProbeQueue(
                        sp.GetRequiredService<IMessageQueue>(), sp.GetRequiredService<IAfterCommit>(),
                        sp.GetRequiredService<TimeProvider>(), window)));
            }));
            for (var index = 0; index < size; index++)
            {
                await using var scope = producer.Services.CreateAsyncScope();
                var dispatch = scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
                var claim = Assert.IsType<OutboxDispatchClaim>((await dispatch.ClaimNextAsync([sender.Key], ct)).Value);
                if (index is 0 or 1 or size - 1)
                    interrupted.Add(claim);
                else
                    await dispatch.CompleteAsync(claim.MessageId, claim.LeaseId, OutboxDeliveryReceipt.Accepted(), ct);
                await Task.Delay(150, ct);
            }
            await WaitForAsync(admin, "SELECT bool_and(published_at IS NOT NULL) FROM dispatch.dispatch_events", null, ct);
            await using var count = admin.CreateCommand("SELECT count(*)::int FROM dispatch.dispatch_events WHERE delivery_at IS NOT NULL");
            return Assert.IsType<int>(await count.ExecuteScalarAsync(ct)) - previous;
        }

        async Task FinishAsync(int expected, string name, int failures)
        {
            await WaitForAsync(admin, $"SELECT count(*)={expected} FROM dispatch.dispatch_effects WHERE status='done'", null, ct);
            await ReportAsync($"{name} / vencimiento");
            await VerifyAsync(failures);
        }

        async Task VerifyAsync(int failures)
        {
            Assert.Equal(0, sender.Calls);
            await using var check = admin.CreateCommand("""
                SELECT count(*) FILTER (WHERE "Status"='Sent')=$1
                    AND count(*) FILTER (WHERE "Status"='Uncertain' AND "LastErrorCode"=$2 AND "LeaseId" IS NULL AND "Id"=ANY($3))=$4
                    AND bool_and("Attempts"=1)
                FROM platform."OutboxMessages" WHERE "Channel"=$5
                """);
            check.Parameters.AddWithValue(2 * size - 6);
            check.Parameters.AddWithValue(OutboxMessage.InterruptedCode);
            check.Parameters.AddWithValue(interrupted.Take(failures).Select(c => c.MessageId).ToArray());
            check.Parameters.AddWithValue(failures);
            check.Parameters.AddWithValue(sender.Key);
            Assert.True((bool)(await check.ExecuteScalarAsync(ct))!);
        }

        async Task ResetAsync()
        {
            await using var reset = stats.CreateCommand("SELECT pg_stat_statements_reset()");
            await reset.ExecuteNonQueryAsync(ct);
        }

        async Task ReportAsync(string phase)
        {
            await using var read = stats.CreateCommand("""
                SELECT CASE WHEN rolname <> 'mt_app' THEN rolname
                            WHEN query LIKE '%OutboxMessages%' THEN 'outbox'
                            WHEN query LIKE '%route_message%' THEN 'ruta'
                            ELSE 'aplicación restante' END,
                       sum(calls)::bigint, round(sum(total_exec_time)::numeric,2), sum(wal_bytes), sum(shared_blks_hit)
                FROM pg_stat_statements JOIN pg_roles ON userid=oid
                WHERE rolname IN ('mt_app','file_publisher','file_receiver') AND toplevel
                GROUP BY 1 ORDER BY 1
                """);
            await using var rows = await read.ExecuteReaderAsync(ct);
            while (await rows.ReadAsync(ct))
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"{phase} {rows[0]} calls={rows[1]} ms={rows[2]} wal={rows[3]} hits={rows[4]}");
        }
    }

    private sealed class LeaseProbeSender : IChannelSender
    {
        private int _calls;
        public string Key => "lease-probe";
        public int Calls => Volatile.Read(ref _calls);
        public Task SendAsync(string payload, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            return Task.CompletedTask;
        }
    }

    // Solo para medir una hipótesis con una copia productora y ruta fija. No registrado en la API.
    private sealed class LeaseProbeWindow
    {
        internal DateTime UntilUtc { get; set; }
    }

    private sealed class LeaseProbeQueue(IMessageQueue queue, IAfterCommit afterCommit, TimeProvider clock,
        LeaseProbeWindow window) : IMessageQueue
    {
        public Task SendAsync<T>(T message, CancellationToken ct) where T : class, IQueuedMessage =>
            queue.SendAsync(message, ct);

        public async Task SendAsync<T>(T message, TimeSpan delay, CancellationToken ct) where T : class, IQueuedMessage
        {
            Assert.IsType<DrainOutbox>(message);
            var due = clock.GetUtcNow().UtcDateTime + delay;
            if (window.UntilUtc >= due) return;
            await queue.SendAsync(message, delay + TimeSpan.FromSeconds(5), ct);
            afterCommit.Add(() => window.UntilUtc = due.AddSeconds(5));
        }
    }
}

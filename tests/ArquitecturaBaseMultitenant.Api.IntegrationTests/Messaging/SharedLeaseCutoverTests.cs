using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    [Fact(Explicit = true)]
    public Task Shared_leases_survive_broker_loss_rollback_and_a_late_commit() =>
        RunLeaseScenarioAsync(exhaust: false);

    [Fact(Explicit = true)]
    public Task Shared_leases_measure_the_final_check_and_exhaust_retries_under_lock() =>
        RunLeaseScenarioAsync(exhaust: true);

    private static async Task RunLeaseScenarioAsync(bool exhaust)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(exhaust ? 10 : 6));
        var ct = timeout.Token;
        await using var app = exhaust ? ApiFactory.WithStatementStatistics() : ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        await SharedLeaseProbe.InstallAsync(admin, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var replacement = BuildBroker(password);
        var factory = await StartBrokerAsync(replacement, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await DeclareQueuesAsync(channel, ["outbox"], ct);
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "despliegue", "cambiar-ruta-cola.sql"), ct);
        var sender = new LeaseProbeSender();
        var first = new SharedLeaseProbe();
        var second = new SharedLeaseProbe();
        await using var one = app.WithWebHostBuilder(b => Producer(b, first));
        await using var two = app.WithWebHostBuilder(b => Producer(b, second));
        var a = one.Services;
        var b = two.Services;
        await ChangeRouteAsync(admin, script, "outbox", 1, "rabbitmq", ct);

        var checkAfterDrain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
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
                services.AddScoped<IQueuedMessageConsumer<DrainOutbox>>(sp => new LeaseCheck(
                    sp.GetRequiredService<IOutboxDrainService>(), sp.GetRequiredService<ApplicationDbContext>(),
                    sp.GetRequiredService<TimeProvider>(), sender.Key, checkAfterDrain.Task.IsCompleted));
                services.AddSingleton<IChannelSender>(sender);
            });
        });
        if (exhaust)
        {
            using var active = consumer.CreateClient();
            await MeasureLeaseCheckAsync(app, consumer.Services, sender.Key, ct);
            checkAfterDrain.SetResult();
            await ExhaustAsync();
            return;
        }

        // La primera transacción se cancela después de escribir el aviso. La siguiente debe crear el suyo.
        await SeedAsync(3);
        first.BeforeCommit = _ => throw new OperationCanceledException();
        await Assert.ThrowsAsync<OperationCanceledException>(() => ClaimAsync(a));
        first.BeforeCommit = null;
        await AssertEventsAsync(0);
        var accepted = await ClaimAsync(a);
        var lostA = await ClaimAsync(b);
        var lostB = await ClaimAsync(a);
        await CompleteAsync(a, accepted);
        await AssertEventsAsync(1);
        await ChangeRouteAsync(admin, script, "outbox", 2, "wolverine", ct);
        await LoseAndRestoreAsync(admin, ["outbox"], 1, publisher, password,
            new DispatchMetrics(a.GetRequiredService<IMeterFactory>()), ct);

        using var client = consumer.CreateClient();
        await FinishedAsync(1);
        await using var restored = admin.CreateCommand("""
            SELECT attempts=2 AND published_at IS NOT NULL AND route_generation=2 FROM dispatch.dispatch_events
            """);
        Assert.True((bool)(await restored.ExecuteScalarAsync(ct))!);
        await VerifyAsync(accepted, "Sent");
        await VerifyAsync(lostA);
        await VerifyAsync(lostB);
        TestContext.Current.TestOutputHelper?.WriteLine("Una señal recuperada en el broker de reemplazo, dos interrupciones y una aceptación.");

        // Con la ruta revertida, el próximo aviso debe salir por Wolverine aunque las copias sigan vivas.
        await SeedAsync(1);
        var legacy = await ClaimAsync(b);
        await WaitForAsync(admin, $"""
            SELECT "Status"='Uncertain' FROM platform."OutboxMessages" WHERE "Id"='{legacy.MessageId}'
            """, null, ct);
        await VerifyAsync(legacy);
        await AssertEventsAsync(1);
        await ChangeRouteAsync(admin, script, "outbox", 3, "rabbitmq", ct);
        TestContext.Current.TestOutputHelper?.WriteLine("Wolverine concilió la nueva reserva sin crear eventos RabbitMQ.");

        // Una segunda copia confirma después del vencimiento. El consumidor ya llegó a reservar la señal.
        await SeedAsync(2);
        var early = await ClaimAsync(a);
        await WaitForAsync(admin, """
            SELECT count(*)=1 FROM dispatch.dispatch_events WHERE route_generation=4 AND published_at IS NOT NULL
            """, null, ct);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        second.BeforeCommit = token =>
        {
            waiting.TrySetResult();
            return release.Task.WaitAsync(token);
        };
        var lateTask = ClaimAsync(b);
        try
        {
            await Task.WhenAny(waiting.Task, lateTask).WaitAsync(ct);
            if (lateTask.IsCompleted) await lateTask;
            Assert.True(waiting.Task.IsCompletedSuccessfully);
            await AssertEventsAsync(2);
            await using var observer = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString)
            {
                Database = app.DatabaseName,
            }.ConnectionString);
            using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
            bound.CancelAfter(TimeSpan.FromSeconds(45));
            await WaitForAsync(observer, """
                SELECT EXISTS (SELECT FROM pg_stat_activity waiting JOIN pg_stat_activity holder
                    ON holder.pid=ANY(pg_blocking_pids(waiting.pid))
                    WHERE waiting.usename='file_receiver' AND waiting.wait_event_type='Lock'
                    AND holder.usename='mt_app' AND holder.state='idle in transaction'
                    AND holder.query LIKE '%messaging.probe_lease%')
                """, null, bound.Token);
        }
        finally
        {
            release.TrySetResult();
            second.BeforeCommit = null;
        }
        var late = await lateTask;
        await FinishedAsync(2);
        await CompleteAsync(b, late);
        await VerifyAsync(early);
        await VerifyAsync(late);
        TestContext.Current.TestOutputHelper?.WriteLine("Receptor bloqueado hasta el commit tardío. Ambas reservas conciliadas.");

        // Mismo bloqueo de una reserva confirmada, con y sin la comprobación al finalizar el drenaje.
        var closed = await BlockedAsync(3, guard: false);
        checkAfterDrain.SetResult();
        await BlockedAsync(closed + 1, guard: true);
        Assert.Equal(0, sender.Calls);
        Assert.Equal(0u, await channel.MessageCountAsync("failed.outbox", ct));

        async Task ExhaustAsync()
        {
            await SeedAsync(4);
            var acceptedOnce = await ClaimAsync(a);
            var available = await ClaimAsync(b);
            var prolonged = await ClaimAsync(a);
            var stuck = await ClaimAsync(b);
            await CompleteAsync(a, acceptedOnce);
            await AssertEventsAsync(1);
            await using var db = await admin.OpenConnectionAsync(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await HoldAsync(db, tx, stuck.MessageId);
            await using var other = await admin.OpenConnectionAsync(ct);
            await using var transient = await other.BeginTransactionAsync(ct);
            await HoldAsync(other, transient, prolonged.MessageId);

            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                await WaitForAsync(admin, $"""
                    SELECT count(*)=1 FROM dispatch.dispatch_effects WHERE status='ready'
                        AND attempts={attempt} AND not_before IS NOT NULL
                    """, null, ct);
                TestContext.Current.TestOutputHelper?.WriteLine($"Intento {attempt} en {watch.Elapsed.TotalSeconds:F2} s");
                await VerifyAsync(acceptedOnce, "Sent");
                await VerifyAsync(available);
                if (attempt == 2) await transient.RollbackAsync(ct);
                if (attempt == 3) await VerifyAsync(prolonged);
            }
            await WaitForAsync(admin, """
                SELECT count(*)=1 FROM dispatch.dispatch_effects
                WHERE status='failed' AND attempts=4 AND not_before IS NULL AND attempt_token IS NULL
                """, null, ct);
            using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
            bound.CancelAfter(TimeSpan.FromSeconds(15));
            while (await channel.MessageCountAsync("failed.outbox", bound.Token) == 0)
                await Task.Delay(100, bound.Token);
            TestContext.Current.TestOutputHelper?.WriteLine($"Agotado en {watch.Elapsed.TotalSeconds:F2} s");
            await tx.RollbackAsync(ct);
            await AssertEventsAsync(1);
            await using var pending = admin.CreateCommand("""
                SELECT "LeaseId"=$2 AND "Status"='Pending' AND "LeaseExpiresAtUtc"<=clock_timestamp()
                FROM platform."OutboxMessages" WHERE "Id"=$1
                """);
            pending.Parameters.AddWithValue(stuck.MessageId);
            pending.Parameters.AddWithValue(stuck.LeaseId);
            Assert.True((bool)(await pending.ExecuteScalarAsync(ct))!);

            // Simular la intervención puntual del operador. El evento fallido conserva su historial.
            await using var manual = a.CreateAsyncScope();
            Assert.True((await manual.ServiceProvider.GetRequiredService<IOutboxDrainService>()
                .EnqueueSignalAsync(null, ct)).IsSuccess);
            await FinishedAsync(1);
            await CompleteAsync(b, stuck);
            await VerifyAsync(stuck);
            await VerifyAsync(available);
            await VerifyAsync(prolonged);
            await VerifyAsync(acceptedOnce, "Sent");
            await AssertEventsAsync(2);
            Assert.Equal(1u, await channel.MessageCountAsync("failed.outbox", ct));
            Assert.Equal(0, sender.Calls);
        }

        async Task HoldAsync(NpgsqlConnection db, NpgsqlTransaction tx, Guid id)
        {
            await using var hold = new NpgsqlCommand("""
                SELECT "Id" FROM platform."OutboxMessages" WHERE "Id"=$1 FOR UPDATE
                """, db, tx);
            hold.Parameters.AddWithValue(id);
            Assert.Equal(id, await hold.ExecuteScalarAsync(ct));
        }

        async Task<int> BlockedAsync(int expected, bool guard)
        {
            await SeedAsync(2);
            var locked = await ClaimAsync(a);
            var free = await ClaimAsync(b);
            await AssertEventsAsync(expected);
            await using (var db = await admin.OpenConnectionAsync(ct))
            await using (var tx = await db.BeginTransactionAsync(ct))
            {
                await HoldAsync(db, tx, locked.MessageId);
                if (guard)
                {
                    using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    bound.CancelAfter(TimeSpan.FromSeconds(45));
                    await WaitForAsync(admin, """
                        SELECT EXISTS (SELECT FROM dispatch.dispatch_effects
                            WHERE status='ready' AND attempts=1 AND not_before IS NOT NULL)
                        """, null, bound.Token);
                }
                else await FinishedAsync(expected);
                await VerifyAsync(free);
                await tx.RollbackAsync(ct);
            }
            if (guard)
            {
                await FinishedAsync(expected);
                await AssertEventsAsync(expected);
                await using var repeated = admin.CreateCommand("""
                    SELECT count(*) FROM dispatch.dispatch_effects WHERE status='done' AND attempts=2
                    """);
                Assert.Equal(1L, await repeated.ExecuteScalarAsync(ct));
                TestContext.Current.TestOutputHelper?.WriteLine("La reentrega del mismo evento recuperó la fila tras el desbloqueo.");
            }
            else
            {
                await using var pending = admin.CreateCommand("""
                    SELECT "Status"='Pending' AND "LeaseExpiresAtUtc"<=clock_timestamp() AND "LeaseId"=$2
                    FROM platform."OutboxMessages" WHERE "Id"=$1
                    """);
                pending.Parameters.AddWithValue(locked.MessageId);
                pending.Parameters.AddWithValue(locked.LeaseId);
                if (await pending.ExecuteScalarAsync(ct) is true)
                {
                    TestContext.Current.TestOutputHelper?.WriteLine("SKIP LOCKED dejó una reserva vencida. Se emite una señal manual.");
                    await using var manual = a.CreateAsyncScope();
                    var signal = manual.ServiceProvider.GetRequiredService<IOutboxDrainService>();
                    Assert.True((await signal.EnqueueSignalAsync(null, ct)).IsSuccess);
                    await FinishedAsync(++expected);
                }
            }
            await VerifyAsync(locked);
            return expected;
        }

        void Producer(IWebHostBuilder builder, SharedLeaseProbe probe) =>
            builder.ConfigureTestServices(services =>
            {
                // En este ensayo no se llama al proveedor. Se acorta la reserva solo en los dos productores.
                services.AddSingleton<IOptions<OutboxOptions>>(Options.Create(new OutboxOptions
                {
                    LeaseSeconds = 8,
                    DrainInBackground = false,
                }));
                services.AddSingleton<IChannelSender>(sender);
                probe.Register(services);
            });

        async Task SeedAsync(int count)
        {
            for (var index = 0; index < count; index++)
                await OutboxDrainSignalTests.EnqueuePayloadAsync(a, sender.Key, $"item-{Guid.NewGuid():N}", enqueueSignal: false);
        }

        async Task<OutboxDispatchClaim> ClaimAsync(IServiceProvider provider)
        {
            await using var scope = provider.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
            return Assert.IsType<OutboxDispatchClaim>((await service.ClaimNextAsync([sender.Key], ct)).Value);
        }

        async Task CompleteAsync(IServiceProvider provider, OutboxDispatchClaim claim)
        {
            await using var scope = provider.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
            await service.CompleteAsync(claim.MessageId, claim.LeaseId, OutboxDeliveryReceipt.Accepted(), ct);
        }

        async Task AssertEventsAsync(int count)
        {
            await using var read = admin.CreateCommand("SELECT count(*)::int FROM dispatch.dispatch_events WHERE queue='outbox'");
            Assert.Equal(count, await read.ExecuteScalarAsync(ct));
        }

        async Task FinishedAsync(int count)
        {
            using var bound = CancellationTokenSource.CreateLinkedTokenSource(ct);
            bound.CancelAfter(TimeSpan.FromSeconds(45));
            await WaitForAsync(admin, $"SELECT count(*)={count} FROM dispatch.dispatch_effects WHERE status='done'", null, bound.Token);
        }

        async Task VerifyAsync(OutboxDispatchClaim claim, string status = "Uncertain")
        {
            await using var check = admin.CreateCommand("""
                SELECT "Status"=$2 AND "Attempts"=1 AND "LeaseId" IS NULL
                    AND ("Status"='Sent' OR "LastErrorCode"=$3)
                FROM platform."OutboxMessages" WHERE "Id"=$1
                """);
            check.Parameters.AddWithValue(claim.MessageId);
            check.Parameters.AddWithValue(status);
            check.Parameters.AddWithValue(OutboxMessage.InterruptedCode);
            Assert.True((bool)(await check.ExecuteScalarAsync(ct))!);
        }
    }

    // Solo para el canal de prueba. El transporte ya tiene un presupuesto de reintentos por señal.
    private sealed class LeaseCheck(IOutboxDrainService drain, ApplicationDbContext db, TimeProvider clock,
        string channel, bool enabled) : IQueuedMessageConsumer<DrainOutbox>
    {
        public async Task<Result> ConsumeAsync(DrainOutbox message, CancellationToken ct)
        {
            var result = await drain.ConsumeAsync(message, ct);
            if (!enabled || result.IsFailure) return result;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (await db.OutboxMessages.AnyAsync(m => m.Channel == channel && m.LeaseId != null
                && m.LeaseExpiresAtUtc <= nowUtc, ct))
                throw new TimeoutException("An expired reservation is still locked.");
            return result;
        }
    }
}

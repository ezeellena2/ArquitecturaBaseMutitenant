using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed class DispatchReceiverTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Redeliveries_keep_their_scope_lease_and_retry_budget_until_durable_closure()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider();
        var probe = new Probe();
        var catalog = new QueuedMessageCatalog([probe]);
        var options = Options.Create(new QueueOptions());
        await using var services = new ServiceCollection().AddSingleton<IQueuedMessageConsumer<Signal>>(probe).BuildServiceProvider();
        var jobs = new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance);
        var runner = new QueuedMessageRunner(jobs, [probe], [], NullLogger<QueuedMessageRunner>.Instance);
        var connection = new NpgsqlConnectionStringBuilder(factory.AdminConnectionString) { Pooling = true, MaxPoolSize = 1, MinPoolSize = 0 };
        await using var db = NpgsqlDataSource.Create(connection.ConnectionString);
        var receiver = new DispatchReceiver(db, new DispatchMessageReader(catalog), runner, clock, options);
        const string origin = "receiver";
        var lineage = Guid.NewGuid();
        await using var setup = db.CreateCommand("INSERT INTO dispatch.dispatch_owner(origin,lineage_id) VALUES ('receiver',$1)");
        setup.Parameters.AddWithValue(lineage);
        await setup.ExecuteNonQueryAsync(ct);

        var id = await InsertAsync();
        Assert.Equal(DispatchAction.Reject, (await receiver.ReceiveAsync(origin, Guid.NewGuid(), "work", id, Contract, ct)).Action);
        Assert.Equal(DispatchAction.Reject, (await receiver.ReceiveAsync(origin, lineage, "files", id, Contract, ct)).Action);
        Assert.Equal(DispatchAction.Reject, (await receiver.ReceiveAsync(origin, lineage, "work", id, "probe.other", ct)).Action);
        Assert.Equal(DispatchAction.Defer, (await DeliverAsync(id)).Action);
        Assert.Equal("ready:0", await StateAsync(id));
        probe.Ready = true;
        clock.Advance(TimeSpan.FromSeconds(options.Value.KeyRingRetrySeconds + 1));
        probe.Throw = true;
        for (var i = 0; i < 3; i++)
        {
            var retry = await DeliverAsync(id);
            Assert.Equal(DispatchAction.Defer, retry.Action);
            var due = Assert.IsType<DateTimeOffset>(retry.RetryAt);
            Assert.InRange(due - clock.GetUtcNow(), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(10));
            var early = await DeliverAsync(id);
            Assert.Equal(DispatchAction.Defer, early.Action);
            Assert.Equal(due, early.RetryAt);
            clock.SetUtcNow(due.AddMilliseconds(1));
        }
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(id)).Action);
        Assert.Equal("failed:4", await StateAsync(id));
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(id)).Action);
        Assert.Equal(4, probe.Calls);
        Assert.Equal(1, probe.GiveUps);

        var future = await InsertAsync(version: 2);
        clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal(DispatchAction.Defer, (await DeliverAsync(future)).Action);
        clock.Advance(TimeSpan.FromSeconds(options.Value.UnknownMessageMaxAgeSeconds + 1));
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(future)).Action);
        Assert.Equal("failed:0", await StateAsync(future));

        probe.Throw = false;
        var good = await InsertAsync();
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(good)).Action);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(good)).Action);
        Assert.Equal("done:1", await StateAsync(good));
        Assert.Equal(5, probe.Calls);

        var forged = await InsertAsync();
        await using var mismatch = db.CreateCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id)
            VALUES ('receiver',$1,1,gen_random_uuid())
            """);
        mismatch.Parameters.AddWithValue(forged);
        await mismatch.ExecuteNonQueryAsync(ct);
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(forged)).Action);
        Assert.Equal("ready:0", await StateAsync(forged));

        // Todavía no existe historial de consumo cuando llegan dos revisiones del mismo efecto.
        var previous = await InsertAsync();
        var current = await InsertAsync(effect: previous, revision: 2);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(previous)).Action);
        Assert.Equal("done:0", await StateAsync(previous));
        Assert.Equal(5, probe.Calls);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(current)).Action);
        Assert.Equal(6, probe.Calls);

        var stale = await InsertAsync();
        var crossScope = await InsertAsync(effect: stale, revision: 2, otherTenant: true);
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(stale)).Action);
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(crossScope)).Action);
        Assert.Null(await StateAsync(stale));

        var abandoned = await InsertAsync();
        await using var claim = db.CreateCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,attempt_token,lease_expires_at)
            VALUES ('receiver',$1,1,'sending',gen_random_uuid(),$2)
            """);
        claim.Parameters.AddWithValue(abandoned);
        claim.Parameters.AddWithValue(clock.GetUtcNow().AddMinutes(1));
        await claim.ExecuteNonQueryAsync(ct);
        Assert.Equal(DispatchAction.Defer, (await DeliverAsync(abandoned)).Action);
        Assert.Equal("sending:0", await StateAsync(abandoned));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(abandoned)).Action);
        Assert.Equal("review:0", await StateAsync(abandoned));
        Assert.Equal(6, probe.Calls);

        // Los cuatro consumidores llegan al proveedor incluso con una sola conexión disponible.
        probe.Hold = true;
        var concurrent = new Guid[4];
        for (var i = 0; i < concurrent.Length; i++) concurrent[i] = await InsertAsync();
        var tasks = concurrent.Select(DeliverAsync).ToArray();
        try
        {
            await probe.AllStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
            Assert.Equal(DispatchAction.Defer, (await DeliverAsync(concurrent[0])).Action);
        }
        finally
        {
            probe.Release.TrySetResult();
        }
        Assert.All(await Task.WhenAll(tasks), result => Assert.Equal(DispatchAction.Ack, result.Action));
        Assert.Equal(10, probe.Calls);

        // Dos lecturas pueden ver el mismo efecto nuevo antes de la escritura condicional.
        var raced = await InsertAsync();
        var copies = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => DeliverAsync(raced)));
        Assert.All(copies, copy => Assert.True(copy.Action is DispatchAction.Ack or DispatchAction.Defer));
        Assert.Equal("done:1", await StateAsync(raced));
        Assert.Equal(11, probe.Calls);

        // El publicador ya escribió, pero todavía no confirmó su transacción. La lectura ve
        // la versión anterior y FOR SHARE espera al publicador al intentar reservar.
        await RaceAsync("published_at=clock_timestamp(), published_by=1, attempts=1", DispatchAction.Ack);
        await RaceAsync("payload=convert_to('{}','UTF8')", DispatchAction.Defer);
        await RaceAsync("effect_key=gen_random_uuid()", DispatchAction.Defer);
        await RaceAsync("contract_version=2", DispatchAction.Defer);
        await RaceAsync("delivery_at=clock_timestamp()+interval '1 hour'", DispatchAction.Defer);
        await RaceAsync("quarantined=true", DispatchAction.Defer);

        // Una señal recuperable ya perdió una reserva. Un segundo fallo sigue consumiendo
        // presupuesto, pero no debe impedir el tercer intento ni duplicar el efecto al repetirlo.
        probe.Hold = false;
        probe.Throw = true;
        probe.Drain = true;
        var drains = new QueuedMessageCatalog([probe]);
        var drainRunner = new QueuedMessageRunner(jobs, [probe], [], NullLogger<QueuedMessageRunner>.Instance);
        var drain = new DispatchReceiver(db, new DispatchMessageReader(drains), drainRunner, clock, options);
        var recovered = await InsertAsync();
        claim.Parameters[0].Value = recovered;
        Assert.Equal(1, await claim.ExecuteNonQueryAsync(ct));
        var before = probe.Calls;
        var deferred = await drain.ReceiveAsync(origin, lineage, "work", recovered, Contract, ct);
        Assert.Equal(DispatchAction.Defer, deferred.Action);
        Assert.Equal("ready:2", await StateAsync(recovered));
        clock.SetUtcNow(Assert.IsType<DateTimeOffset>(deferred.RetryAt).AddMilliseconds(1));
        probe.Throw = false;
        for (var delivery = 0; delivery < 2; delivery++)
            Assert.Equal(DispatchAction.Ack, (await drain.ReceiveAsync(origin, lineage, "work", recovered, Contract, ct)).Action);
        Assert.Equal("done:3", await StateAsync(recovered));
        Assert.Equal(before + 2, probe.Calls);
        Assert.Equal(1, probe.GiveUps);

        // Tras los reintentos ordinarios solo queda un aviso diferido, sin repetir la señal.
        var stuck = await InsertAsync();
        probe.Throw = true;
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var retry = await drain.ReceiveAsync(origin, lineage, "work", stuck, Contract, ct);
            Assert.Equal(DispatchAction.Defer, retry.Action);
            var next = Assert.IsType<DateTimeOffset>(retry.RetryAt);
            Assert.True(next >= clock.GetUtcNow().AddSeconds(8));
            clock.SetUtcNow(next.AddMilliseconds(1));
        }
        Assert.Equal(DispatchAction.Reject, (await drain.ReceiveAsync(origin, lineage, "work", stuck, Contract, ct)).Action);
        Assert.Equal("failed:5", await StateAsync(stuck));
        Assert.Equal(DispatchAction.Ack, (await drain.ReceiveAsync(origin, lineage, "work", stuck, Contract, ct)).Action);

        async Task RaceAsync(string change, DispatchAction expected)
        {
            var key = await InsertAsync();
            var calls = probe.Calls;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var token = timeout.Token;
            await using var writer = new NpgsqlConnection(factory.AdminConnectionString);
            await writer.OpenAsync(token);
            await using var tx = await writer.BeginTransactionAsync(token);
            await using var update = writer.CreateCommand();
            update.CommandText = $"UPDATE dispatch.dispatch_events SET {change} WHERE event_id=$1";
            update.Parameters.AddWithValue(key);
            Assert.Equal(1, await update.ExecuteNonQueryAsync(token));
            var delivery = receiver.ReceiveAsync(origin, lineage, "work", key, Contract, token);
            await using var waiting = writer.CreateCommand();
            waiting.CommandText = """
                SELECT EXISTS (SELECT FROM pg_stat_activity
                WHERE datname=current_database() AND pg_backend_pid()=ANY(pg_blocking_pids(pid)))
                """;
            while (await waiting.ExecuteScalarAsync(token) is not true)
            {
                Assert.False(delivery.IsCompleted);
                await Task.Delay(10, token);
            }
            await tx.CommitAsync(token);
            Assert.Equal(expected, (await delivery).Action);
            Assert.Equal(calls + (expected == DispatchAction.Ack ? 1 : 0), probe.Calls);
            Assert.Equal(expected == DispatchAction.Ack ? "done:1" : null, await StateAsync(key));
        }

        Task<DispatchDecision> DeliverAsync(Guid eventId) =>
            receiver.ReceiveAsync(origin, lineage, "work", eventId, Contract, ct);

        async Task<Guid> InsertAsync(int version = 1, Guid? effect = null, int revision = 1, bool otherTenant = false)
        {
            var eventId = Guid.NewGuid();
            await using var cmd = db.CreateCommand("""
                INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id)
                VALUES ($1,'receiver',$4,$5,$2,$3,'work',convert_to('{"TenantId":null}', 'UTF8'),CASE WHEN $6 THEN gen_random_uuid() END)
                """);
            cmd.Parameters.AddWithValue(eventId);
            cmd.Parameters.AddWithValue(Contract);
            cmd.Parameters.AddWithValue(version);
            cmd.Parameters.AddWithValue(effect ?? eventId);
            cmd.Parameters.AddWithValue(revision);
            cmd.Parameters.AddWithValue(otherTenant);
            await cmd.ExecuteNonQueryAsync(ct);
            return eventId;
        }

        async Task<string?> StateAsync(Guid eventId)
        {
            await using var cmd = db.CreateCommand("""
                SELECT status || ':' || attempts FROM dispatch.dispatch_effects WHERE origin='receiver' AND effect_key=$1 AND revision=1
                """);
            cmd.Parameters.AddWithValue(eventId);
            return (string?)await cmd.ExecuteScalarAsync(ct);
        }
    }

    private const string Contract = "probe.receive";
    private sealed record Signal(Guid? TenantId) : IQueuedMessage;

    private sealed class Probe : IQueuedMessageContributor, IQueuedMessageConsumer<Signal>, IKeyRingReadiness
    {
        public bool Ready { get; set; }
        public bool Drain { get; set; }
        public bool Throw { get; set; }
        private int _calls;
        private int _held;
        public int Calls => _calls;
        public bool Hold { get; set; }
        public TaskCompletionSource AllStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int GiveUps { get; private set; }
        public IEnumerable<QueuedMessageDefinition> Messages =>
            [QueuedMessageDefinition.For<Signal>(Contract, Enumerable.Repeat(TimeSpan.FromSeconds(8), 3).ToArray(),
                requiresKeyRing: true, runsAsPlatform: true) with { IsDrainSignal = Drain }];

        public Task<bool> MatchesAsync(CancellationToken cancellationToken) => Task.FromResult(Ready);

        public async Task<Result> ConsumeAsync(Signal message, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            if (Throw) throw new InvalidOperationException();
            if (Hold)
            {
                if (Interlocked.Increment(ref _held) == 4) AllStarted.TrySetResult();
                await Release.Task.WaitAsync(ct);
            }
            return Result.Success();
        }

        public Task GiveUpAsync(Signal message, CancellationToken ct)
        {
            GiveUps++;
            return Task.CompletedTask;
        }
    }
}

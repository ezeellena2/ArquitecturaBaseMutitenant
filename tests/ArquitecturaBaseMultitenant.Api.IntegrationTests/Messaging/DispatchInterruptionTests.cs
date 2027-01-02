using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed class DispatchInterruptionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("forms.resume-activation", false)]
    [InlineData("forms.prepare-published-document-rereads", false)]
    [InlineData("forms.auto-load-document", false)]
    [InlineData("whatsapp.resend-lost-flow-reply", false)]
    [InlineData("whatsapp.check-waiting-notices", false)]
    [InlineData("whatsapp.recheck-waiting-notices", false)]
    [InlineData("whatsapp.recheck-broadcasts", false)]
    [InlineData("whatsapp.ask-person-question", false)]
    [InlineData("whatsapp.deliver-person-answer", false)]
    [InlineData("whatsapp.resume-person-question", false)]
    [InlineData("whatsapp.save-assistant-action", false)]
    [InlineData("forms.read-document", true)]
    [InlineData("forms.extract-document", true)]
    [InlineData("assistant.transcribe-audio", true)]
    [InlineData("whatsapp.prepare-form-document", false)]
    public async Task Expired_reservations_and_timeouts_obey_each_contract(string identity, bool close)
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider();
        var definition = factory.Services.GetRequiredService<QueuedMessageCatalog>().All.Single(item => item.Identity == identity);
        var probe = new Probe(definition, clock);
        var reader = new DispatchMessageReader(new QueuedMessageCatalog([probe]));
        await using var services = new ServiceCollection().AddSingleton<IQueuedMessageConsumer<Signal>>(probe).BuildServiceProvider();
        var jobs = new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance);
        var log = new FakeLogger<QueuedMessageRunner>();
        var runner = new QueuedMessageRunner(jobs, [probe], [], log);
        await using var db = NpgsqlDataSource.Create(factory.AdminConnectionString);
        var receiver = new DispatchReceiver(db, reader, runner, clock, Options.Create(new QueueOptions()));
        var lineage = Guid.NewGuid();
        var origin = lineage.ToString("N");
        await using var setup = db.CreateCommand("INSERT INTO dispatch.dispatch_owner(origin,lineage_id) VALUES ($1,$2)");
        setup.Parameters.AddWithValue(origin);
        setup.Parameters.AddWithValue(lineage);
        await setup.ExecuteNonQueryAsync(ct);

        var expired = await InsertAsync(true);
        Assert.Equal(DispatchAction.Defer, (await DeliverAsync(expired)).Action);
        clock.Advance(TimeSpan.FromMinutes(1));
        if (close)
        {
            probe.Ready = false;
            var waiting = await DeliverAsync(expired);
            Assert.Equal(DispatchAction.Defer, waiting.Action);
            probe.Ready = true;
            Assert.Equal(DispatchAction.Defer, (await DeliverAsync(expired)).Action);
            Assert.Equal(0, probe.Calls);
            clock.SetUtcNow(Assert.IsType<DateTimeOffset>(waiting.RetryAt).AddSeconds(1));
        }
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(expired)).Action);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(expired)).Action);
        Assert.Equal(1, probe.Calls);
        Assert.Equal(0, probe.Closures);

        var timeout = await InsertAsync(false);
        probe.Timeout = true;
        Assert.Equal(0, TimeCuts());
        var decision = await DeliverAsync(timeout);
        Assert.Equal(DispatchAction.Defer, decision.Action);
        Assert.Equal(1, TimeCuts());
        clock.SetUtcNow(Assert.IsType<DateTimeOffset>(decision.RetryAt).AddSeconds(1));
        probe.Timeout = false;
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(timeout)).Action);
        Assert.Equal(3, probe.Calls);
        Assert.Equal(0, probe.Closures);

        var last = await InsertAsync(true, definition.RetryDelays.Count);
        clock.Advance(TimeSpan.FromMinutes(1));
        probe.FailClosure = true;
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(last)).Action);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(last)).Action);
        await using var state = db.CreateCommand("SELECT status FROM dispatch.dispatch_effects WHERE origin=$1 AND effect_key=$2");
        state.Parameters.AddWithValue(origin);
        state.Parameters.AddWithValue(last);
        Assert.Equal(close ? "review" : "failed", await state.ExecuteScalarAsync(ct));
        Assert.Equal(3, probe.Calls);
        Assert.Equal(close ? 1 : 0, probe.Closures);

        probe.FailClosure = false;
        probe.WrapCancellation = true;
        probe.Timeout = true;
        var wrapped = await InsertAsync(false);
        Assert.Equal(DispatchAction.Defer, (await DeliverAsync(wrapped)).Action);
        Assert.Equal(2, TimeCuts());
        if (close)
        {
            probe.Stall = true;
            foreach (var abandoned in new[] { true, false })
            {
                var stalled = await InsertAsync(true, definition.RetryDelays.Count - (abandoned ? 0 : 1));
                clock.Advance(TimeSpan.FromMinutes(1));
                Assert.Equal(DispatchAction.Reject, (await DeliverAsync(stalled)).Action);
                Assert.Equal(DispatchAction.Ack, (await DeliverAsync(stalled)).Action);
                state.Parameters[1].Value = stalled;
                Assert.Equal("review", await state.ExecuteScalarAsync(ct));
            }
            Assert.Equal(3, probe.Closures);
            Assert.Equal(5, probe.Calls);
        }

        // Cancelar no es una excepción: si no queda anotado, un mensaje que nunca entra en su plazo se repite sin que nadie lo vea.
        int TimeCuts() => log.Collector.GetSnapshot().Count(entry => entry.Level == LogLevel.Error
            && entry.Message.Contains("ran out of time", StringComparison.Ordinal));

        Task<DispatchDecision> DeliverAsync(Guid id) => receiver.ReceiveAsync(origin, lineage, definition.Queue, id, identity, ct);

        async Task<Guid> InsertAsync(bool reserved, int attempts = 0)
        {
            var id = Guid.NewGuid();
            await using var insert = db.CreateCommand("""
                WITH event AS (
                    INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload)
                    VALUES ($1,$2,$1,1,$3,1,$4,convert_to('{"TenantId":null}', 'UTF8')) RETURNING *
                )
                INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,attempt_token,lease_expires_at,attempts)
                SELECT origin,effect_key,revision,'sending',gen_random_uuid(),$5,$7 FROM event WHERE $6
                """);
            insert.Parameters.AddWithValue(id);
            insert.Parameters.AddWithValue(origin);
            insert.Parameters.AddWithValue(identity);
            insert.Parameters.AddWithValue(definition.Queue);
            insert.Parameters.AddWithValue(clock.GetUtcNow().AddSeconds(1));
            insert.Parameters.AddWithValue(reserved);
            insert.Parameters.AddWithValue(attempts);
            await insert.ExecuteNonQueryAsync(ct);
            return id;
        }
    }

    private sealed record Signal(Guid? TenantId) : IQueuedMessage;

    private sealed class Probe(QueuedMessageDefinition definition, FakeTimeProvider clock)
        : IQueuedMessageContributor, IQueuedMessageConsumer<Signal>, IKeyRingReadiness
    {
        public IEnumerable<QueuedMessageDefinition> Messages =>
            [definition with { MessageType = typeof(Signal), ResolvesTenantKind = false, RunsAsPlatform = true }];
        public int Calls { get; private set; }
        public int Closures { get; private set; }
        public bool Timeout { get; set; }
        public bool Stall { get; set; }
        public bool FailClosure { get; set; }
        public bool WrapCancellation { get; set; }
        public bool Ready { get; set; } = true;

        public Task<bool> MatchesAsync(CancellationToken cancellationToken) => Task.FromResult(Ready);

        public Task<Result> ConsumeAsync(Signal message, CancellationToken ct)
        {
            Calls++;
            if (Timeout) clock.Advance(definition.EffectiveExecutionTimeout);
            if (WrapCancellation && ct.IsCancellationRequested) throw new TimeoutException();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Result.Success());
        }

        public Task GiveUpAsync(Signal message, CancellationToken ct)
        {
            Closures++;
            if (Stall) clock.Advance(TimeSpan.FromSeconds(31));
            ct.ThrowIfCancellationRequested();
            if (FailClosure) throw new InvalidOperationException();
            return Task.CompletedTask;
        }
    }
}

internal static class ExpiredDispatch
{
    internal static async Task DeliverAsync<T>(ApiFactory factory, IServiceProvider services, T message, CancellationToken ct,
        bool exhausted = false, TimeProvider? clock = null)
        where T : class, IQueuedMessage
    {
        var catalog = services.GetRequiredService<QueuedMessageCatalog>();
        var definition = catalog.GetRequired(typeof(T));
        await using var db = NpgsqlDataSource.Create(factory.AdminConnectionString);
        var receiver = new DispatchReceiver(db, new DispatchMessageReader(catalog), services.GetRequiredService<QueuedMessageRunner>(),
            clock ?? TimeProvider.System, services.GetRequiredService<IOptions<QueueOptions>>());
        var id = Guid.NewGuid();
        var origin = id.ToString("N");
        await using var seed = db.CreateCommand("""
            WITH owner AS (
                INSERT INTO dispatch.dispatch_owner(origin,lineage_id) VALUES ($1,$2) RETURNING origin
            ), event AS (
                INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id)
                SELECT $2,origin,$2,1,$3,1,$4,$5,$6 FROM owner RETURNING *
            )
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempt_token,lease_expires_at,attempts)
            SELECT origin,effect_key,revision,tenant_id,'sending',gen_random_uuid(),clock_timestamp()-interval '1 minute',$7 FROM event
            """);
        seed.Parameters.AddWithValue(origin);
        seed.Parameters.AddWithValue(id);
        seed.Parameters.AddWithValue(definition.Identity);
        seed.Parameters.AddWithValue(definition.Queue);
        seed.Parameters.AddWithValue(JsonSerializer.SerializeToUtf8Bytes(message));
        seed.Parameters.AddWithValue(message.TenantId!.Value);
        seed.Parameters.AddWithValue(exhausted ? definition.RetryDelays.Count : 0);
        await seed.ExecuteNonQueryAsync(ct);
        Task<DispatchDecision> DeliverAsync() => receiver.ReceiveAsync(origin, id, definition.Queue, id, definition.Identity, ct);
        Assert.Equal(exhausted ? DispatchAction.Reject : DispatchAction.Ack, (await DeliverAsync()).Action);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync()).Action);
        await using var result = db.CreateCommand("SELECT status FROM dispatch.dispatch_effects WHERE origin=$1 AND effect_key=$2");
        result.Parameters.AddWithValue(origin);
        result.Parameters.AddWithValue(id);
        Assert.Equal(exhausted ? "failed" : "done", await result.ExecuteScalarAsync(ct));
    }
}

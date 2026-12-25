using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    [Fact]
    public async Task Turn_handoff_rolls_back_and_an_interrupted_final_attempt_gets_one_bounded_recovery()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        var probe = new HandoffProbe();
        await using var host = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            ApiFactory.RemoveHostedServices(services);
            services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(probe));
        }));
        var services = host.Services;
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        await using (var inactive = services.CreateAsyncScope())
        {
            var turns = inactive.ServiceProvider.GetRequiredService<OrganizationTurnQueue>();
            var inactiveId = Guid.NewGuid();
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                turns.TryHoldAsync(new DownloadChatMedia(null, inactiveId), inactiveId, TimeSpan.FromMinutes(1), ct));
            Assert.Contains("73e27ddeb", failure.Message, StringComparison.Ordinal);
        }
        await using var activate = admin.CreateCommand("""
            UPDATE dispatch.routes SET origin='local', rabbit=true, generation=2 WHERE family='whatsapp';
            SELECT lineage_id FROM dispatch.dispatch_owner WHERE origin='local'
            """);
        var lineage = Assert.IsType<Guid>(await activate.ExecuteScalarAsync(ct));
        var catalog = services.GetRequiredService<QueuedMessageCatalog>();
        var definition = catalog.GetRequired(typeof(DownloadChatMedia));
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var receiver = new DispatchReceiver(admin, new DispatchMessageReader(catalog),
            services.GetRequiredService<QueuedMessageRunner>(), clock, services.GetRequiredService<IOptions<QueueOptions>>());
        await using var scope = services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        DownloadChatMedia? sent = null;
        await uow.ExecuteInTransactionAsync(async token =>
        {
            sent = await queue.TrySendAsync(id => new DownloadChatMedia(null, id), TimeSpan.Zero, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        var turn = Assert.IsType<DownloadChatMedia>(sent);
        var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<DownloadChatMedia>>();
        await using (var slot = await services.GetRequiredService<IExclusiveSlots>().TryTakeAsync(
            OrganizationTurnConsumer<DownloadChatMedia>.SlotScope(definition), Guid.Empty, ct))
        {
            Assert.NotNull(slot);
            await Assert.ThrowsAsync<InvalidOperationException>(() => consumer.ConsumeAsync(turn, ct));
            Assert.False(probe.Reached);
            await using var active = admin.CreateCommand("SELECT turn_id FROM dispatch.turn_reservations");
            Assert.Equal(turn.TurnId, await active.ExecuteScalarAsync(ct));
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => consumer.ConsumeAsync(turn, ct));
        Assert.True(probe.Reached);
        await using var mark = admin.CreateCommand("SELECT turn_id FROM dispatch.turn_reservations WHERE contract='whatsapp.download-chat-media'");
        Assert.Equal(turn.TurnId, await mark.ExecuteScalarAsync(ct));

        await using var insert = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempts,attempt_token,lease_expires_at)
            SELECT origin,effect_key,revision,tenant_id,'sending',$1,gen_random_uuid(),now()-interval '1 minute'
            FROM dispatch.dispatch_events WHERE queue='whatsapp' RETURNING effect_key
            """);
        insert.Parameters.AddWithValue(definition.RetryDelays.Count);
        var id = Assert.IsType<Guid>(await insert.ExecuteScalarAsync(ct));
        probe.Fail = false;
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync()).Action);
        Assert.Null(await mark.ExecuteScalarAsync(ct));
        await using var state = admin.CreateCommand("SELECT status || ':' || attempts FROM dispatch.dispatch_effects WHERE effect_key=$1");
        state.Parameters.AddWithValue(id);
        Assert.Equal("done:" + (definition.RetryDelays.Count + 2), await state.ExecuteScalarAsync(ct));

        await using var interrupt = admin.CreateCommand("""
            UPDATE dispatch.dispatch_effects SET status='sending',attempts=$1,resolved_at=NULL,
                attempt_token=gen_random_uuid(),lease_expires_at=now()-interval '1 minute' WHERE effect_key=$2
            """);
        interrupt.Parameters.AddWithValue(definition.RetryDelays.Count + 1);
        interrupt.Parameters.AddWithValue(id);
        Assert.Equal(1, await interrupt.ExecuteNonQueryAsync(ct));
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync()).Action);
        Assert.Equal("review:" + (definition.RetryDelays.Count + 2), await state.ExecuteScalarAsync(ct));
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync()).Action);

        // Una excepción en el último intento vuelve una sola vez con el mismo ID. Si persiste queda en revisión.
        probe.Fail = true;
        await using var reset = admin.CreateCommand("""
            UPDATE dispatch.dispatch_effects SET status='ready',attempts=$1,resolved_at=NULL,not_before=NULL
            WHERE effect_key=$2
            """);
        reset.Parameters.AddWithValue(definition.RetryDelays.Count);
        reset.Parameters.AddWithValue(id);
        Assert.Equal(1, await reset.ExecuteNonQueryAsync(ct));
        var retry = await DeliverAsync();
        Assert.Equal(DispatchAction.Defer, retry.Action);
        var due = Assert.IsType<DateTimeOffset>(retry.RetryAt);
        Assert.True(due >= clock.GetUtcNow() + definition.RetryDelays[^1]);
        Assert.Equal(DispatchAction.Defer, (await DeliverAsync()).Action);
        Assert.Equal(turn.TurnId, await mark.ExecuteScalarAsync(ct));
        clock.SetUtcNow(due.AddSeconds(1));
        Assert.Equal("ready:" + (definition.RetryDelays.Count + 1), await state.ExecuteScalarAsync(ct));
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync()).Action);
        Assert.Null(await mark.ExecuteScalarAsync(ct));
        Assert.Equal("review:" + (definition.RetryDelays.Count + 2), await state.ExecuteScalarAsync(ct));
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync()).Action);
        await using var count = admin.CreateCommand("SELECT count(*) FROM dispatch.dispatch_events WHERE queue='whatsapp'");
        Assert.Equal(1L, await count.ExecuteScalarAsync(ct));

        Task<DispatchDecision> DeliverAsync() => receiver.ReceiveAsync("local", lineage, definition.Queue, id, definition.Identity, ct);
    }

    [Fact]
    public async Task A_turn_releases_and_replaces_only_its_own_lane_while_a_producer_is_waiting()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(db, ct);
        await using var activate = db.CreateCommand("""
            UPDATE dispatch.routes SET origin='local', rabbit=true, generation=2 WHERE family='whatsappassistant'
            """);
        Assert.Equal(1, await activate.ExecuteNonQueryAsync(ct));
        var tenant = Guid.NewGuid();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner = Assert.IsType<RunWhatsAppAssistantTurns>(await SendAsync(0));
        var another = Assert.IsType<RunWhatsAppAssistantTurns>(await SendAsync(1));
        var successor = SendAsync(1, another);
        await released.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        var producer = SendAsync(1, delay: TimeSpan.FromMinutes(2));
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(10));
            await using var blocked = db.CreateCommand("""
                SELECT EXISTS(SELECT FROM pg_locks l JOIN pg_stat_activity a ON a.pid=l.pid
                    WHERE a.datname = current_database() AND l.locktype='transactionid' AND NOT l.granted)
                """);
            while (!producer.IsCompleted && await blocked.ExecuteScalarAsync(limit.Token) is not true)
                await Task.Delay(50, limit.Token);
            Assert.False(producer.IsCompleted);
        }
        finally
        {
            finish.SetResult();
        }
        var next = Assert.IsType<RunWhatsAppAssistantTurns>(await successor);
        Assert.Null(await producer);
        await using var current = db.CreateCommand("SELECT array_agg(turn_id ORDER BY lane) FROM dispatch.turn_reservations");
        Assert.Equal(new[] { owner.TurnId!.Value, next.TurnId!.Value }, (Guid[])(await current.ExecuteScalarAsync(ct))!);
        await using var count = db.CreateCommand("SELECT count(*) FROM dispatch.dispatch_events WHERE queue='whatsappassistant'");
        Assert.Equal(3L, await count.ExecuteScalarAsync(ct));

        async Task<RunWhatsAppAssistantTurns?> SendAsync(int lane, RunWhatsAppAssistantTurns? previous = null, TimeSpan? delay = null)
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
            var queue = scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>();
            RunWhatsAppAssistantTurns? result = null;
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                if (previous is not null)
                {
                    Assert.True(await queue.TryReleaseForHandoffAsync(previous, previous.TurnId!.Value, token));
                    released.SetResult();
                    await finish.Task.WaitAsync(token);
                }

                result = await queue.TrySendOnLaneAsync((key, slot) => new RunWhatsAppAssistantTurns(tenant, key, slot), lane, delay ?? TimeSpan.Zero, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            return result;
        }
    }

    private sealed class HandoffProbe : DbCommandInterceptor
    {
        internal bool Fail { get; set; } = true;
        internal bool Reached { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("SELECT LEAST(", StringComparison.Ordinal)
                && command.CommandText.Contains("PlatformWhatsAppChatFiles", StringComparison.Ordinal))
            {
                Reached = true;
                if (Fail) throw new InvalidOperationException("Interrupted after releasing the turn");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}

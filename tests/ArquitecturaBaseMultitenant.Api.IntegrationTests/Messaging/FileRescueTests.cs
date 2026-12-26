using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// El rescate de un borrado que ya nadie está haciendo: la copia que lo reservó se cayó y el aviso no volvió, o el efecto quedó
/// en revisión. La reserva se compara con la hora de PostgreSQL.
/// </summary>
public sealed partial class DispatchCutoverTests
{
    private const string Reserved = "sending";
    private const string InReview = "review";
    private static readonly TimeSpan Expired = TimeSpan.FromMinutes(-1);
    private static readonly TimeSpan StillHeld = TimeSpan.FromDays(1);

    [Fact]
    public async Task Two_runs_at_once_request_abandoned_and_reviewed_deletions_once_and_leave_a_live_reservation_alone()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var store = new FailingStore();
        await using var host = RescueHost(app, store, clock);
        await using var replica = RescueHost(app, store, clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));

        // Por dueño: un lote de dos que quedó a medias, uno en revisión, uno que se está borrando y uno en uso.
        Tenant?[] owners = [null, NewBusiness("Norte"), NewBusiness("Sur")];
        var released = new List<(Guid? Owner, Guid[] Lost, Guid Held, Guid Active)>();
        foreach (var owner in owners)
        {
            var ids = await AddFilesAsync(host.Services, owner, 5, ct);
            await ReleaseFilesAsync(host.Services, owner?.Id, ids[..2], ct);
            await ReleaseFilesAsync(host.Services, owner?.Id, [ids[2]], ct);
            await ReleaseFilesAsync(host.Services, owner?.Id, [ids[3]], ct);
            await LeaveAsync(admin, ids[0], Reserved, Expired, ct);
            await LeaveAsync(admin, ids[2], InReview, default, ct);
            await LeaveAsync(admin, ids[3], Reserved, StillHeld, ct);
            released.Add((owner?.Id, ids[..3], ids[3], ids[4]));
        }

        clock.Advance(TimeSpan.FromHours(2));
        _ = replica.Services;
        await Task.WhenAll(RunSafetyNetAsync(host), RunSafetyNetAsync(replica));
        await RunSafetyNetAsync(host);

        foreach (var (owner, lost, held, active) in released)
        {
            foreach (var id in lost)
                Assert.Equal("1:failed 2:-", await HistoryAsync(admin, id, ct));
            Assert.Equal($"1:{Reserved}", await HistoryAsync(admin, held, ct));
            Assert.Equal("", await HistoryAsync(admin, active, ct));
            var attempts = await AttemptsAsync(host.Services, owner, [.. lost, held, active], ct);
            Assert.Equal([1, 1, 1, 0, 0], attempts);
        }

        // El aviso viejo que vuelve tarde ya está cerrado. El nuevo tiene su revisión y no se descarta como visto.
        var deliver = await ReceiverAsync(admin, host.Services, clock, ct);
        foreach (var id in await EventsAsync(admin, 1, ct))
            Assert.NotEqual(DispatchAction.Reject, (await deliver(id)).Action);
        Assert.Empty(store.Calls);
        foreach (var id in await EventsAsync(admin, 2, ct))
            Assert.Equal(DispatchAction.Ack, (await deliver(id)).Action);

        Assert.Equal(released.Sum(owner => owner.Lost.Length), store.Calls.Count);
        Assert.All(store.Calls.Values, calls => Assert.Equal(1, calls));
        foreach (var (owner, lost, held, active) in released)
        {
            var left = await AttemptsAsync(host.Services, owner, [.. lost, held, active], ct);
            Assert.Equal([0, 0], left);
        }
    }

    [Fact]
    public async Task A_rescue_and_a_late_redelivery_of_the_same_deletion_never_both_run()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var store = new FailingStore();
        await using var host = RescueHost(app, store, clock);
        await using var replica = RescueHost(app, store, clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var deliver = await ReceiverAsync(admin, host.Services, clock, ct);
        // Arrancar la réplica tarda más que lo que conviene tener esperando a la reentrega.
        _ = replica.Services;

        // Gana el rescate: la reentrega espera su cierre, lo encuentra terminado y no borra. Otra corrida del rescate en ese
        // momento tampoco lo toma ni se queda esperando.
        var first = Assert.Single(await AddFilesAsync(host.Services, null, 1, ct));
        await ReleaseFilesAsync(host.Services, null, [first], ct);
        await LeaveAsync(admin, first, Reserved, Expired, ct);
        var original = Assert.Single(await EventsAsync(admin, 1, ct));
        clock.Advance(TimeSpan.FromHours(2));
        Task<DispatchDecision>? late = null;
        await RescueAsync(first, async () =>
        {
            late = deliver(original);
            await WaitForAsync(admin, """
                SELECT EXISTS (SELECT FROM pg_stat_activity
                WHERE datname=current_database() AND cardinality(pg_blocking_pids(pid))>0)
                """, late, ct);
            await RunSafetyNetAsync(replica);
        });
        Assert.Equal(DispatchAction.Defer, (await late!).Action);
        Assert.Equal(DispatchAction.Ack, (await deliver(original)).Action);
        Assert.Empty(store.Calls);
        Assert.Equal("1:failed 2:-", await HistoryAsync(admin, first, ct));
        Assert.Equal(DispatchAction.Ack, (await deliver(Assert.Single(await EventsAsync(admin, 2, ct)))).Action);
        Assert.Equal(1, Assert.Single(store.Calls).Value);

        // Gana la reentrega: entre el reclamo y el encolado otra copia ya lo está borrando, así que no sale otro pedido.
        store.Calls.Clear();
        var second = Assert.Single(await AddFilesAsync(host.Services, null, 1, ct));
        await ReleaseFilesAsync(host.Services, null, [second], ct);
        await LeaveAsync(admin, second, Reserved, Expired, ct);
        clock.Advance(TimeSpan.FromHours(2));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.WaitForStorage = (_, token) =>
        {
            entered.TrySetResult();
            return gate.Task.WaitAsync(token);
        };
        var pending = (await EventsAsync(admin, 1, ct)).Single(id => id != original);
        Task<DispatchDecision>? running = null;
        try
        {
            await RescueAsync(second, beforeSending: async () =>
            {
                running = deliver(pending);
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
            });
            Assert.Equal($"1:{Reserved}", await HistoryAsync(admin, second, ct));
        }
        finally
        {
            gate.TrySetResult();
        }
        Assert.Equal(DispatchAction.Ack, (await running!).Action);
        Assert.Equal("1:done", await HistoryAsync(admin, second, ct));
        Assert.Equal(1, Assert.Single(store.Calls).Value);

        async Task RescueAsync(Guid file, Func<Task>? afterSending = null, Func<Task>? beforeSending = null)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var page = await services.GetRequiredService<IStoredFileRepository>()
                    .ClaimReleasedPageAsync(nowUtc - StoredFileCleanupPolicy.ReleasedGrace, nowUtc, token);
                Assert.Equal(file, Assert.Single(page).Id);
                if (beforeSending is not null) await beforeSending();
                await services.GetRequiredService<IMessageQueue>().SendAsync(new DeleteStoredFiles(null, [file]), token);
                if (afterSending is not null) await afterSending();
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(result.IsSuccess);
        }
    }

    [Fact]
    public async Task A_deletion_left_halfway_every_time_waits_between_rescues_stops_at_the_last_one_and_a_reset_requests_it_again()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var store = new FailingStore();
        await using var host = RescueHost(app, store, clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var organization = NewBusiness("Siempre a medias");
        var file = Assert.Single(await AddFilesAsync(host.Services, organization, 1, ct));
        await ReleaseFilesAsync(host.Services, organization.Id, [file], ct);
        await LeaveAsync(admin, file, Reserved, Expired, ct);
        Assert.Equal(0, await RescueAsync());
        clock.Advance(StoredFileCleanupPolicy.ReleasedGrace + TimeSpan.FromMinutes(1));

        for (var rescue = 1; rescue <= StoredFileCleanupPolicy.MaxRescueAttempts; rescue++)
        {
            Assert.Equal(1, await RescueAsync());
            await LeaveAsync(admin, file, rescue % 2 == 0 ? Reserved : InReview, Expired, ct);
            // Vuelve a quedar a medias, pero la espera se duplica desde una hora hasta un día.
            var wait = TimeSpan.FromHours(Math.Min(Math.Pow(2, rescue - 1), StoredFileCleanupPolicy.MaxRescueDelay.TotalHours));
            clock.Advance(wait - TimeSpan.FromSeconds(1));
            Assert.Equal(0, await RescueAsync());
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        // Con los intentos agotados no vuelve a la cola: la fila queda liberada para revisar.
        clock.Advance(StoredFileCleanupPolicy.MaxRescueDelay);
        Assert.Equal(0, await RescueAsync());
        var attempts = await AttemptsAsync(host.Services, organization.Id, [file], ct);
        Assert.Equal(StoredFileCleanupPolicy.MaxRescueAttempts, Assert.Single(attempts));
        Assert.Empty(store.Calls);

        // El reintento a mano que explica docs/rules/archivos.md pide una revisión nueva aunque el contador vuelva a cero.
        await InScopeAsync(host.Services, organization.Id, services => services.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async token => Result.Success(await services.GetRequiredService<ApplicationDbContext>().Database
                .ExecuteSqlAsync($"""UPDATE tenant."StoredFiles" SET "CleanupAttempts" = 0, "CleanupDueAtUtc" = NULL WHERE "Id" = {file}""", token)),
                CommitPolicy.OnSuccess, ct));
        Assert.Equal(1, await RescueAsync());
        var deliver = await ReceiverAsync(admin, host.Services, clock, ct);
        var requested = Assert.Single(await EventsAsync(admin, StoredFileCleanupPolicy.MaxRescueAttempts + 2, ct));
        Assert.Equal(DispatchAction.Ack, (await deliver(requested)).Action);
        Assert.Empty(await AttemptsAsync(host.Services, organization.Id, [file], ct));

        Task<int> RescueAsync() => InScopeAsync(host.Services, organization.Id, async services => (await services
            .GetRequiredService<IStoredFileCleanupService>()
            .RequeueReleasedPageAsync(clock.GetUtcNow().UtcDateTime - StoredFileCleanupPolicy.ReleasedGrace, ct)).Value);
    }

    /// <summary>
    /// El almacén no contesta durante seis horas. El mismo aviso sigue intentando y borra en cuanto vuelve, sin que corra la pasada
    /// diaria: apagada desde el panel, o a la espera de su hora, no cambia nada.
    /// </summary>
    [Fact]
    public async Task A_storage_outage_of_hours_ends_in_the_deletion_without_the_daily_run()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var store = new FailingStore();
        await using var host = RescueHost(app, store, clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var organization = NewBusiness("Almacén caído");
        var files = await AddFilesAsync(host.Services, organization, 3, ct);
        await ReleaseFilesAsync(host.Services, organization.Id, files, ct);
        var deliver = await ReceiverAsync(admin, host.Services, clock, ct);
        var requested = Assert.Single(await EventsAsync(admin, 1, ct));
        store.BeforeDelete = (_, _) => throw new IOException("Simulated storage outage.");

        var back = clock.GetUtcNow() + TimeSpan.FromHours(6);
        var retries = 0;
        while (clock.GetUtcNow() < back)
        {
            var decision = await deliver(requested);
            Assert.Equal(DispatchAction.Defer, decision.Action);
            clock.SetUtcNow(Assert.IsType<DateTimeOffset>(decision.RetryAt));
            retries++;
        }

        Assert.InRange(retries, 10, 20);
        Assert.Equal(new[] { 0, 0, 0 }, await AttemptsAsync(host.Services, organization.Id, files, ct));
        store.BeforeDelete = null;
        Assert.Equal(DispatchAction.Ack, (await deliver(requested)).Action);
        Assert.Empty(await AttemptsAsync(host.Services, organization.Id, files, ct));
        Assert.Equal("1:done", await HistoryAsync(admin, files[0], ct));
    }

    /// <summary>
    /// RabbitMQ perdió la cola: un aviso que nadie llegó a tomar y otro que esperaba su próximo intento. Un día después se vuelven a
    /// pedir solos. Lo que salió hace poco, o espera una fecha que no llegó, sigue en su cola. Si el aviso perdido aparece, no borra.
    /// </summary>
    [Fact]
    public async Task A_deletion_lost_with_the_queue_is_requested_again_and_its_old_notice_finds_it_closed()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var store = new FailingStore();
        await using var host = RescueHost(app, store, clock);
        await using var replica = RescueHost(app, store, clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        Tenant?[] owners = [null, NewBusiness("Cola perdida")];
        var released = new List<(Guid? Owner, Guid[] Lost, Guid[] Queued)>();
        foreach (var owner in owners)
        {
            var ids = await AddFilesAsync(host.Services, owner, 6, ct);
            foreach (var id in ids) await ReleaseFilesAsync(host.Services, owner?.Id, [id], ct);
            await PublishAsync(ids[0], TimeSpan.FromDays(2));
            await PublishAsync(ids[1], TimeSpan.FromDays(2), waiting: TimeSpan.FromHours(-25));
            await PublishAsync(ids[2], TimeSpan.FromHours(23));
            await PublishAsync(ids[3], TimeSpan.FromDays(2), waiting: TimeSpan.FromMinutes(30));
            await PublishAsync(ids[4], TimeSpan.FromDays(2), delivery: TimeSpan.FromMinutes(30));
            released.Add((owner?.Id, ids[..2], ids[2..]));
        }

        clock.Advance(TimeSpan.FromHours(2));
        _ = replica.Services;
        await Task.WhenAll(RunSafetyNetAsync(host), RunSafetyNetAsync(replica));
        await RunSafetyNetAsync(host);

        foreach (var (owner, lost, queued) in released)
        {
            foreach (var id in lost) Assert.Equal("1:failed 2:-", await HistoryAsync(admin, id, ct));
            foreach (var id in queued) Assert.StartsWith("1:", await HistoryAsync(admin, id, ct), StringComparison.Ordinal);
            Assert.Equal(new[] { 1, 1, 0, 0, 0, 0 }, await AttemptsAsync(host.Services, owner, [.. lost, .. queued], ct));
        }

        var deliver = await ReceiverAsync(admin, host.Services, clock, ct);
        foreach (var (_, lost, _) in released)
            foreach (var id in lost) Assert.Equal(DispatchAction.Ack, (await deliver(await EventAsync(id, 1))).Action);
        Assert.Empty(store.Calls);
        foreach (var id in await EventsAsync(admin, 2, ct)) Assert.Equal(DispatchAction.Ack, (await deliver(id)).Action);
        Assert.Equal(released.Sum(owner => owner.Lost.Length), store.Calls.Count);
        foreach (var (owner, lost, _) in released) Assert.Empty(await AttemptsAsync(host.Services, owner, lost, ct));

        // El aviso salió hacia RabbitMQ hace ese tiempo. Con «waiting», una copia lo tomó y quedó esperando su próximo intento.
        async Task PublishAsync(Guid file, TimeSpan ago, TimeSpan? waiting = null, TimeSpan? delivery = null)
        {
            await using var publish = admin.CreateCommand("""
                WITH sent AS (
                    UPDATE dispatch.dispatch_events e SET published_at=clock_timestamp()-$2,published_by=1,delivery_at=clock_timestamp()+$4
                    FROM dispatch.file_members m WHERE m.event_id=e.event_id AND m.file_id=$1 RETURNING e.origin,e.effect_key,e.revision,e.tenant_id
                )
                INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempts,not_before)
                SELECT origin,effect_key,revision,tenant_id,'ready',1,clock_timestamp()+$3 FROM sent WHERE $3 IS NOT NULL
                """);
            publish.Parameters.AddWithValue(file);
            publish.Parameters.AddWithValue(ago);
            publish.Parameters.AddWithValue(NpgsqlDbType.Interval, (object?)waiting ?? DBNull.Value);
            publish.Parameters.AddWithValue(NpgsqlDbType.Interval, (object?)delivery ?? DBNull.Value);
            Assert.Equal(waiting is null ? 0 : 1, await publish.ExecuteNonQueryAsync(ct));
        }

        async Task<Guid> EventAsync(Guid file, int revision)
        {
            await using var read = admin.CreateCommand("SELECT event_id FROM dispatch.file_members WHERE file_id=$1 AND revision=$2");
            read.Parameters.AddWithValue(file);
            read.Parameters.AddWithValue(revision);
            return Assert.IsType<Guid>(await read.ExecuteScalarAsync(ct));
        }
    }

    /// <summary>
    /// La versión anterior se rinde a los minutos y contaba con que otra pasada volviera a la hora. Al arrancar la nueva los vuelve a
    /// pedir, sin esperar la pasada diaria.
    /// </summary>
    [Fact]
    public async Task Starting_a_copy_requests_again_what_the_previous_version_gave_up()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var host = RescueHost(app, new FailingStore(), clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var organization = NewBusiness("Versión anterior");
        var file = Assert.Single(await AddFilesAsync(host.Services, organization, 1, ct));
        await ReleaseFilesAsync(host.Services, organization.Id, [file], ct);
        await LeaveAsync(admin, file, "failed", default, ct);
        clock.Advance(StoredFileCleanupPolicy.ReleasedGrace + TimeSpan.FromMinutes(1));

        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>().ExecuteAsync(clock.GetUtcNow().UtcDateTime, ct);

        Assert.Equal("1:failed 2:-", await HistoryAsync(admin, file, ct));
    }

    /// <summary>Un archivo que el almacén deja colgado gasta su propio plazo: los demás del lote se borran igual y él vuelve después.</summary>
    [Fact]
    public async Task A_file_the_storage_never_answers_does_not_spend_the_time_of_its_batch()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var store = new FailingStore();
        await using var host = RescueHost(app, store, clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var files = await AddFilesAsync(host.Services, null, 5, ct);
        await ReleaseFilesAsync(host.Services, null, files, ct);
        var hung = await InScopeAsync(host.Services, null, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<PlatformStoredFile>().AsNoTracking().Where(file => file.Id == files[0]).Select(file => file.StorageKey).SingleAsync(ct));
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.WaitForStorage = (key, token) =>
        {
            if (key != hung) return Task.CompletedTask;
            waiting.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, token);
        };
        var deliver = await ReceiverAsync(admin, host.Services, clock, ct);

        var running = deliver(Assert.Single(await EventsAsync(admin, 1, ct)));
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        clock.Advance(StoredFileCleanupPolicy.FileTimeout);
        var decision = await running.WaitAsync(TimeSpan.FromSeconds(20), ct);

        Assert.Equal(DispatchAction.Defer, decision.Action);
        Assert.Equal(new[] { 0 }, await AttemptsAsync(host.Services, null, files, ct));
        Assert.Equal(5, store.Calls.Count);
    }

    /// <summary>
    /// Varios colgados gastan juntos el plazo del lote. Como el orden cambia en cada intento, los demás salen igual en unas vueltas: si
    /// empezara siempre por los mismos, no saldrían nunca.
    /// </summary>
    [Fact]
    public async Task Files_the_storage_never_answers_do_not_starve_the_rest_of_their_batch()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var store = new FailingStore();
        await using var host = RescueHost(app, store, clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        Guid[] files = [.. (await AddFilesAsync(host.Services, null, 12, ct)).Order()];
        await ReleaseFilesAsync(host.Services, null, files, ct);
        var keys = await InScopeAsync(host.Services, null, services => services.GetRequiredService<ApplicationDbContext>()
            .Set<PlatformStoredFile>().AsNoTracking().Where(file => files.Contains(file.Id)).ToDictionaryAsync(file => file.Id, file => file.StorageKey, ct));
        // Los primeros en el orden de la base: en el plazo del lote entran seis.
        var hung = files[..7].Select(id => keys[id]).ToHashSet(StringComparer.Ordinal);
        store.WaitForStorage = (key, token) =>
        {
            if (!hung.Contains(key)) return Task.CompletedTask;
            clock.Advance(StoredFileCleanupPolicy.FileTimeout);
            token.ThrowIfCancellationRequested();
            throw new InvalidOperationException("The deadline of the file did not fire.");
        };
        var deliver = await ReceiverAsync(admin, host.Services, clock, ct);
        var batch = Assert.Single(await EventsAsync(admin, 1, ct));

        for (var attempt = 0; attempt < 12 && (await AttemptsAsync(host.Services, null, files[7..], ct)).Length > 0; attempt++)
        {
            var decision = await deliver(batch);
            Assert.Equal(DispatchAction.Defer, decision.Action);
            clock.SetUtcNow(Assert.IsType<DateTimeOffset>(decision.RetryAt));
        }

        Assert.Empty(await AttemptsAsync(host.Services, null, files[7..], ct));
        Assert.Equal(7, (await AttemptsAsync(host.Services, null, files, ct)).Length);
    }

    /// <summary>
    /// El aviso que se daba por perdido llega justo cuando el rescate lo está cerrando. Gana la entrega, que ya lo tomó: el rescate no la da
    /// por fallada ni pide otra.
    /// </summary>
    [Fact]
    public async Task A_lost_notice_that_arrives_during_the_rescue_keeps_the_file()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var host = RescueHost(app, new FailingStore(), clock);
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var file = Assert.Single(await AddFilesAsync(host.Services, null, 1, ct));
        await ReleaseFilesAsync(host.Services, null, [file], ct);
        await using (var publish = admin.CreateCommand("UPDATE dispatch.dispatch_events SET published_at=clock_timestamp()-interval '2 days',published_by=1"))
            Assert.Equal(1, await publish.ExecuteNonQueryAsync(ct));
        clock.Advance(StoredFileCleanupPolicy.ReleasedGrace + TimeSpan.FromMinutes(1));

        await using var connection = await admin.OpenConnectionAsync(ct);
        await using var delivery = await connection.BeginTransactionAsync(ct);
        await using (var take = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempt_token,lease_expires_at)
            SELECT origin,effect_key,revision,tenant_id,'sending',gen_random_uuid(),clock_timestamp()+interval '5 minutes' FROM dispatch.dispatch_events
            """, connection, delivery))
            Assert.Equal(1, await take.ExecuteNonQueryAsync(ct));
        var rescue = RunSafetyNetAsync(host);
        await using (var waiting = admin.CreateCommand("""
            SELECT EXISTS(SELECT FROM pg_stat_activity WHERE datname=current_database() AND wait_event_type='Lock' AND query LIKE '%route_files%')
            """))
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            while (await waiting.ExecuteScalarAsync(limit.Token) is not true) await Task.Delay(20, limit.Token);
        }

        await delivery.CommitAsync(ct);
        await rescue;

        Assert.Equal("1:sending", await HistoryAsync(admin, file, ct));
    }

    private static WebApplicationFactory<Program> RescueHost(ApiFactory app, FailingStore store, TimeProvider clock) =>
        app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(clock);
            services.AddSingleton<IFileStore>(store);
            services.AddSingleton<IFileStoreMaintenance>(new LocalFileStore(Options.Create(new LocalFileStoreOptions
            {
                RootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
            })));
        }));

    private static async Task RunSafetyNetAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StoredFileSafetyNetJob>().RunAsync(TestContext.Current.CancellationToken);
    }

    private static Tenant NewBusiness(string name)
    {
        var tenant = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        return tenant;
    }

    private static async Task<TResult> InScopeAsync<TResult>(IServiceProvider root, Guid? owner, Func<IServiceProvider, Task<TResult>> work)
    {
        await using var scope = root.CreateAsyncScope();
        using var access = owner is { } id ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id) : null;
        return await work(scope.ServiceProvider);
    }

    private static async Task<Guid[]> AddFilesAsync(IServiceProvider root, Tenant? owner, int count, CancellationToken ct) =>
        (await InScopeAsync(root, owner?.Id, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            if (owner is not null) services.GetRequiredService<ApplicationDbContext>().Tenants.Add(owner);
            var writer = services.GetRequiredService<StoredFileWriter>();
            return Task.FromResult(Result.Success(Enumerable.Range(0, count).Select(_ => writer.Add(new VerifiedFile("probe",
                Guid.NewGuid().ToString("N"), null, "file.bin", "application/octet-stream", 1, new string('a', 64), null, null, owner?.Id)).Id)
                .ToArray()));
        }, CommitPolicy.OnSuccess, ct))).Value;

    private static async Task ReleaseFilesAsync(IServiceProvider root, Guid? owner, Guid[] ids, CancellationToken ct) =>
        Assert.True((await InScopeAsync(root, owner, services => services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await services.GetRequiredService<StoredFileWriter>().ReleaseAsync(ids, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct))).IsSuccess);

    /// <summary>Los rescates contados de los archivos que siguen, en el orden pedido.</summary>
    private static Task<int[]> AttemptsAsync(IServiceProvider root, Guid? owner, Guid[] ids, CancellationToken ct) =>
        InScopeAsync(root, owner, async services =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            IQueryable<StoredFileBase> files = owner is null ? db.Set<PlatformStoredFile>() : db.Set<StoredFile>();
            var found = await files.AsNoTracking().Where(file => ids.Contains(file.Id)).ToDictionaryAsync(file => file.Id, file => file.CleanupAttempts, ct);
            return ids.Where(found.ContainsKey).Select(id => found[id]).ToArray();
        });

    /// <summary>Deja el último pedido del archivo como lo encuentra el rescate: reservado por una copia que no volvió, o en revisión.</summary>
    private static async Task LeaveAsync(NpgsqlDataSource admin, Guid file, string status, TimeSpan lease, CancellationToken ct)
    {
        await using var leave = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempt_token,lease_expires_at,resolved_at)
            SELECT e.origin,e.effect_key,e.revision,e.tenant_id,$2,
                CASE WHEN $2='sending' THEN gen_random_uuid() END,CASE WHEN $2='sending' THEN clock_timestamp()+$3 END,
                CASE WHEN $2='failed' THEN clock_timestamp() END
            FROM dispatch.dispatch_events e JOIN dispatch.file_members m USING(origin,event_id,revision)
            WHERE m.file_id=$1 ORDER BY e.revision DESC LIMIT 1
            """);
        leave.Parameters.AddWithValue(file);
        leave.Parameters.AddWithValue(status);
        leave.Parameters.AddWithValue(lease);
        Assert.Equal(1, await leave.ExecuteNonQueryAsync(ct));
    }

    /// <summary>Cada revisión pedida del archivo con el estado de su efecto. Un guion todavía no tiene ninguno.</summary>
    private static async Task<string> HistoryAsync(NpgsqlDataSource admin, Guid file, CancellationToken ct)
    {
        await using var read = admin.CreateCommand("""
            SELECT coalesce(string_agg(revision || ':' || coalesce(status,'-'),' ' ORDER BY revision),'')
            FROM dispatch.file_history WHERE file_id=$1
            """);
        read.Parameters.AddWithValue(file);
        return Assert.IsType<string>(await read.ExecuteScalarAsync(ct));
    }

    private static async Task<Guid[]> EventsAsync(NpgsqlDataSource admin, int revision, CancellationToken ct)
    {
        await using var read = admin.CreateCommand("SELECT coalesce(array_agg(event_id),'{}') FROM dispatch.dispatch_events WHERE revision=$1");
        read.Parameters.AddWithValue(revision);
        return Assert.IsType<Guid[]>(await read.ExecuteScalarAsync(ct));
    }

    private static async Task<Func<Guid, Task<DispatchDecision>>> ReceiverAsync(NpgsqlDataSource admin, IServiceProvider services,
        TimeProvider clock, CancellationToken ct)
    {
        await using var owner = admin.CreateCommand("SELECT lineage_id FROM dispatch.dispatch_owner WHERE origin='local'");
        var lineage = Assert.IsType<Guid>(await owner.ExecuteScalarAsync(ct));
        var receiver = new DispatchReceiver(admin, new DispatchMessageReader(services.GetRequiredService<QueuedMessageCatalog>()),
            services.GetRequiredService<QueuedMessageRunner>(), clock, services.GetRequiredService<IOptions<QueueOptions>>());
        return id => receiver.ReceiveAsync("local", lineage, "files", id, "files.delete-stored-files", ct);
    }
}

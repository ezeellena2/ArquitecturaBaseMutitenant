using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    [Fact]
    public async Task File_cutover_script_checks_the_inventory_and_never_toggles_on_replay()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        var path = Path.Combine(AppContext.BaseDirectory, "despliegue", "cambiar-ruta-archivos.sql");
        var script = await File.ReadAllTextAsync(path, ct);
        await using var read = admin.CreateCommand("SELECT lineage_id FROM dispatch.dispatch_owner WHERE origin='local'");
        var lineage = Assert.IsType<Guid>(await read.ExecuteScalarAsync(ct));

        await RejectAsync(1, "rabbitmq", Guid.NewGuid());
        await RejectAsync(1, "invalid", lineage);
        await RejectAsync(1, "pause", lineage);
        await ChangeAsync(1, "rabbitmq", lineage);
        await RejectAsync(1, "rabbitmq", lineage);
        await RejectAsync(1, "pause", lineage);
        await RejectAsync(2, "rabbitmq", lineage);
        var plan = CutoverFor(app.Services.GetRequiredService<QueuedMessageCatalog>(), "files");
        // Como el publicador, usar una sesión directa. Devolverla al pool no cierra el socket.
        await using (var session = DatabaseConnections.ForRoleValidation(app.AdminConnectionString))
        {
            await session.OpenAsync(ct);
            await plan.InspectAsync(session, ct);
            await plan.ProtectAsync(session, ct);
            await RejectAsync(2, "pause", lineage);
        }
        await WaitForRouteReleaseAsync(admin, "files", ct);
        await ChangeAsync(2, "pause", lineage);
        await RejectAsync(2, "pause", lineage);
        await using var route = admin.CreateCommand("""
            SELECT generation=3 AND NOT rabbit AND origin='local' FROM dispatch.routes WHERE family='files'
            """);
        Assert.Equal(true, await route.ExecuteScalarAsync(ct));

        async Task RejectAsync(int generation, string target, Guid expected)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => ChangeAsync(generation, target, expected));
            Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        }

        async Task ChangeAsync(int generation, string target, Guid expected)
        {
            await using var db = await admin.OpenConnectionAsync(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await using var request = new NpgsqlCommand("""
                CREATE TEMP TABLE file_cutover ON COMMIT DROP AS
                SELECT current_database() AS db, 'local'::text AS origin, $1 AS lineage_id,
                       $2::bigint AS generation, $3 AS target
                """, db, tx);
            request.Parameters.AddWithValue(expected);
            request.Parameters.AddWithValue(generation);
            request.Parameters.AddWithValue(target);
            await request.ExecuteNonQueryAsync(ct);
            await using var apply = new NpgsqlCommand(script, db, tx);
            await apply.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
    }

    // El cierre del cliente puede terminar antes de que PostgreSQL libere el bloqueo de sesión.
    // Esta única sentencia espera la liberación y su transacción implícita termina antes de la pausa.
    private static async Task WaitForRouteReleaseAsync(NpgsqlDataSource db, string family, CancellationToken ct)
    {
        await using var wait = db.CreateCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('dispatch:local:retired:' || $1::text,0))");
        wait.Parameters.AddWithValue(family);
        wait.CommandTimeout = 5;
        await wait.ExecuteNonQueryAsync(ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Historical_release_without_an_envelope_blocks_cutover_and_does_not_lose_a_cleanup_attempt(bool organization)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var ct = timeout.Token;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var store = new FailingStore();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IFileStore>(store)));
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenant = organization ? Tenant.CreateBusiness("File recovery", requiresApproval: false) : null;
        if (tenant is not null) Assert.True(tenant.Activate().IsSuccess);
        using var access = tenant is null ? null : services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var work = services.GetRequiredService<IUnitOfWork>();
        var writer = services.GetRequiredService<StoredFileWriter>();
        var key = Guid.NewGuid().ToString("N");
        var file = await work.ExecuteInTransactionAsync(_ =>
        {
            if (tenant is not null) services.GetRequiredService<ApplicationDbContext>().Tenants.Add(tenant);
            return Task.FromResult(Result.Success(writer.Add(new VerifiedFile("probe", key, null, "file.bin",
                "application/octet-stream", 1, new string('a', 64), null, null, tenant?.Id)).Id));
        }, CommitPolicy.OnSuccess, ct);

        // Simula una baja histórica cuyo sobre ya no está en ninguna bandeja. El primer rescate
        // sube el contador antes de elegir el transporte, incluso si ahora la ruta es RabbitMQ.
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var repo = services.GetRequiredService<IStoredFileRepository>();
        var released = await work.ExecuteInTransactionAsync(async token =>
            Result.Success(await repo.MarkReleasedAsync([file.Value], now, token)), CommitPolicy.OnSuccess, ct);
        Assert.Equal(file.Value, Assert.Single(released.Value));
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        await using var db = await admin.OpenConnectionAsync(ct);
        var plan = CutoverFor(services.GetRequiredService<QueuedMessageCatalog>(), "files");
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => plan.InspectAsync(db, ct));
        Assert.Contains("files", blocked.Message, StringComparison.Ordinal);
        var cleanup = services.GetRequiredService<ArquitecturaBaseMultitenant.Application.Interfaces.Services.IStoredFileCleanupService>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => cleanup.RequeueReleasedPageAsync(now.AddHours(2), ct));
        Assert.Empty(store.Calls);
        await using var pending = admin.CreateCommand(organization
            ? """SELECT "CleanupAttempts" FROM tenant."StoredFiles" WHERE "Id"=$1 AND "ReleasedAtUtc" IS NOT NULL"""
            : """SELECT "CleanupAttempts" FROM platform."PlatformStoredFiles" WHERE "Id"=$1 AND "ReleasedAtUtc" IS NOT NULL""");
        pending.Parameters.AddWithValue(file.Value);
        Assert.Equal(0, await pending.ExecuteScalarAsync(ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.InspectAsync(db, ct));
        Assert.Empty(plan.ActiveFamilies);
        await using var copies = admin.CreateCommand("SELECT count(*) FROM dispatch.file_history");
        Assert.Equal(0L, await copies.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task A_partial_batch_retries_only_live_files_and_rescues_the_survivors_on_the_original_route()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var store = new FailingStore();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IFileStore>(store)));
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var writer = services.GetRequiredService<StoredFileWriter>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var keys = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid().ToString("N")).ToArray();
        var created = await work.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success(keys.Select(key =>
            writer.Add(new VerifiedFile("probe", key, null, "file.bin", "application/octet-stream",
                1, new string('a', 64), null, null, null)).Id).ToArray())), CommitPolicy.OnSuccess, ct);
        var ids = created.Value;
        Assert.True((await work.ExecuteInTransactionAsync(async token =>
        {
            await writer.ReleaseAsync(ids, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct)).IsSuccess);

        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var receiver = new DispatchReceiver(admin, new DispatchMessageReader(services.GetRequiredService<QueuedMessageCatalog>()),
            services.GetRequiredService<QueuedMessageRunner>(), clock, services.GetRequiredService<IOptions<QueueOptions>>());
        await using var owner = admin.CreateCommand("SELECT lineage_id FROM dispatch.dispatch_owner WHERE origin='local'");
        var lineage = Assert.IsType<Guid>(await owner.ExecuteScalarAsync(ct));
        await using var original = admin.CreateCommand("SELECT event_id FROM dispatch.dispatch_events WHERE file_count=100");
        var batch = Assert.IsType<Guid>(await original.ExecuteScalarAsync(ct));
        Task<DispatchDecision> DeliverAsync(Guid id) =>
            receiver.ReceiveAsync("local", lineage, "files", id, "files.delete-stored-files", ct);

        // Un lote pendiente con propietario RabbitMQ no necesita la escucha anterior.
        await using (var db = await admin.OpenConnectionAsync(ct))
        {
            var plan = CutoverFor(services.GetRequiredService<QueuedMessageCatalog>(), "files");
            await plan.InspectAsync(db, ct);
            Assert.Contains("files", plan.ActiveFamilies);
        }

        // Ni una discrepancia del índice ni un cuerpo trucado autorizan borrar un subconjunto.
        await using var corrupt = admin.CreateCommand("UPDATE dispatch.file_members SET file_id=$1 WHERE file_id=$2");
        var different = Guid.NewGuid();
        corrupt.Parameters.AddWithValue(different);
        corrupt.Parameters.AddWithValue(ids[0]);
        Assert.Equal(1, await corrupt.ExecuteNonQueryAsync(ct));
        Assert.Equal(DispatchAction.Reject, (await DeliverAsync(batch)).Action);
        Assert.Empty(store.Calls);
        corrupt.Parameters[0].Value = ids[0];
        corrupt.Parameters[1].Value = different;
        Assert.Equal(1, await corrupt.ExecuteNonQueryAsync(ct));

        store.Blocked.UnionWith(keys[..3]);
        var now = clock.GetUtcNow().UtcDateTime.AddHours(2);
        var cleanup = services.GetRequiredService<ArquitecturaBaseMultitenant.Application.Interfaces.Services.IStoredFileCleanupService>();
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var decision = await DeliverAsync(batch);
            if (attempt == 4)
            {
                Assert.Equal(DispatchAction.Reject, decision.Action);
                break;
            }
            Assert.Equal(DispatchAction.Defer, decision.Action);
            if (attempt == 1)
            {
                Assert.Equal(1, await SwitchAsync(admin, 2, ct));
                Assert.Equal(0, (await cleanup.RequeueReleasedPageAsync(now, ct)).Value);
                store.Blocked.Remove(keys[2]);
            }
            clock.SetUtcNow(decision.RetryAt!.Value.AddMilliseconds(1));
        }
        Assert.All(keys[3..], key => Assert.Equal(1, store.Calls[key]));
        Assert.Equal(2, store.Calls[keys[2]]);
        Assert.Equal(2, (await cleanup.RequeueReleasedPageAsync(now, ct)).Value);
        await using var rescue = admin.CreateCommand("""
            SELECT e.event_id FROM dispatch.dispatch_events e JOIN dispatch.file_members m USING(event_id,origin,revision)
            WHERE e.revision=2 AND e.route_generation=2 AND e.file_count=2
            GROUP BY e.event_id HAVING count(*)=2 AND bool_and(m.file_id=ANY($1))
            """);
        rescue.Parameters.AddWithValue(ids[..2]);
        var next = Assert.IsType<Guid>(await rescue.ExecuteScalarAsync(ct));
        store.Blocked.Clear();
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(batch)).Action);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(next)).Action);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(next)).Action);
        Assert.All(keys[..2], key => Assert.Equal(5, store.Calls[key]));
        Assert.Equal(0, (await cleanup.RequeueReleasedPageAsync(now, ct)).Value);
        await using var left = admin.CreateCommand("""SELECT count(*) FROM platform."PlatformStoredFiles" WHERE "Id"=ANY($1)""");
        left.Parameters.AddWithValue(ids);
        Assert.Equal(0L, await left.ExecuteScalarAsync(ct));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Interrupted_file_deletion_reclaims_only_after_expiry_and_never_exceeds_four_attempts(
        bool timeout, bool exhaust)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var store = new FailingStore();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IFileStore>(store)));
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(db, ct);
        Assert.Equal(1, await SwitchAsync(db, 1, ct));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var writer = services.GetRequiredService<StoredFileWriter>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var key = Guid.NewGuid().ToString("N");
        var thumbnail = Guid.NewGuid().ToString("N");
        var file = await work.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success(writer.Add(
            new VerifiedFile("probe", key, thumbnail, "probe.png", "image/png", 1, new string('a', 64), 1, 1, null)).Id)),
            CommitPolicy.OnSuccess, ct);
        Assert.True((await work.ExecuteInTransactionAsync(async token =>
        {
            await writer.ReleaseAsync([file.Value], token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct)).IsSuccess);

        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        await using var owner = db.CreateCommand("SELECT lineage_id FROM dispatch.dispatch_owner WHERE origin='local'");
        var lineage = Assert.IsType<Guid>(await owner.ExecuteScalarAsync(ct));
        await using var original = db.CreateCommand("SELECT event_id FROM dispatch.dispatch_events WHERE file_count=1");
        var batch = Assert.IsType<Guid>(await original.ExecuteScalarAsync(ct));
        Task<DispatchDecision> DeliverAsync(CancellationToken token) =>
            new DispatchReceiver(db, new DispatchMessageReader(services.GetRequiredService<QueuedMessageCatalog>()),
                services.GetRequiredService<QueuedMessageRunner>(), clock, services.GetRequiredService<IOptions<QueueOptions>>())
                .ReceiveAsync("local", lineage, "files", batch, "files.delete-stored-files", token);

        for (var attempt = 1; attempt <= (exhaust ? 4 : 1); attempt++)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            store.BeforeDelete = (name, token) =>
            {
                if (name != thumbnail) return;
                if (timeout) clock.Advance(TimeSpan.FromSeconds(61));
                else stop.Cancel();
                token.ThrowIfCancellationRequested();
            };
            DispatchDecision pending;
            if (timeout)
            {
                pending = await DeliverAsync(ct);
            }
            else
            {
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DeliverAsync(stop.Token));
                store.BeforeDelete = null;
                pending = await DeliverAsync(ct);
            }
            Assert.Equal(attempt, store.Calls[key]);
            if (timeout && attempt == 4)
            {
                Assert.Equal(DispatchAction.Reject, pending.Action);
                break;
            }
            Assert.Equal(DispatchAction.Defer, pending.Action);
            var due = Assert.IsType<DateTimeOffset>(pending.RetryAt);
            var early = await DeliverAsync(ct);
            Assert.Equal(DispatchAction.Defer, early.Action);
            // PostgreSQL conserva microsegundos, el reloj de .NET también cuenta décimas de microsegundo.
            Assert.InRange(due - Assert.IsType<DateTimeOffset>(early.RetryAt), TimeSpan.Zero, TimeSpan.FromTicks(9));
            clock.SetUtcNow(due.AddMilliseconds(1));
        }

        store.BeforeDelete = null;
        if (!exhaust || !timeout)
            Assert.Equal(exhaust ? DispatchAction.Reject : DispatchAction.Ack, (await DeliverAsync(ct)).Action);
        Assert.Equal(DispatchAction.Ack, (await DeliverAsync(ct)).Action);
        await using var state = db.CreateCommand("""
            SELECT f.status || ':' || f.attempts || ':' || messaging.can_rescue_file($1,NULL)::text
            FROM dispatch.dispatch_effects f JOIN dispatch.dispatch_events e USING(origin,effect_key,revision)
            WHERE e.event_id=$2
            """);
        state.Parameters.AddWithValue(file.Value);
        state.Parameters.AddWithValue(batch);
        Assert.Equal(exhaust ? "failed:4:true" : "done:2:false", await state.ExecuteScalarAsync(ct));
        Assert.Equal(exhaust ? 4 : 2, store.Calls[key]);
        Assert.Equal(store.Calls[key], store.Calls[thumbnail]);
        await using var remaining = db.CreateCommand("""SELECT count(*) FROM platform."PlatformStoredFiles" WHERE "Id"=$1""");
        remaining.Parameters.AddWithValue(file.Value);
        Assert.Equal(exhaust ? 1L : 0L, await remaining.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task A_slow_file_store_does_not_block_another_organization_with_one_receiver_connection()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        var store = new FailingStore();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IFileStore>(store)));
        await using var db = NpgsqlDataSource.Create(DatabaseConnections.DispatchReceiver(app.AdminConnectionString));
        await InstallOriginAsync(db, ct);
        Assert.Equal(1, await SwitchAsync(db, 1, ct));
        await using var owner = db.CreateCommand("SELECT lineage_id FROM dispatch.dispatch_owner WHERE origin='local'");
        var lineage = Assert.IsType<Guid>(await owner.ExecuteScalarAsync(ct));
        var services = host.Services;
        var receiver = new DispatchReceiver(db, new DispatchMessageReader(services.GetRequiredService<QueuedMessageCatalog>()),
            services.GetRequiredService<QueuedMessageRunner>(), TimeProvider.System, services.GetRequiredService<IOptions<QueueOptions>>());
        var slow = await PrepareAsync("Slow");
        var fast = await PrepareAsync("Fast");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.WaitForStorage = (key, token) =>
        {
            if (key != slow.Key) return Task.CompletedTask;
            entered.TrySetResult();
            return release.Task.WaitAsync(token);
        };

        var blocked = DeliverAsync(slow.Id);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
            var completed = await DeliverAsync(fast.Id).WaitAsync(TimeSpan.FromSeconds(10), ct);
            Assert.Equal(DispatchAction.Ack, completed.Action);
            Assert.False(blocked.IsCompleted);
            Assert.Equal(DispatchAction.Ack, (await DeliverAsync(fast.Id)).Action);
            Assert.Equal(DispatchAction.Defer, (await DeliverAsync(slow.Id)).Action);
        }
        finally
        {
            release.TrySetResult();
        }
        Assert.Equal(DispatchAction.Ack, (await blocked).Action);
        Assert.Equal(2, store.Calls.Count);
        Assert.Equal(1, store.Calls[fast.Key]);
        Assert.Equal(1, store.Calls[slow.Key]);

        Task<DispatchDecision> DeliverAsync(Guid id) =>
            receiver.ReceiveAsync("local", lineage, "files", id, "files.delete-stored-files", ct);

        async Task<(Guid Id, string Key)> PrepareAsync(string name)
        {
            var tenant = Tenant.CreateBusiness(name, requiresApproval: false);
            Assert.True(tenant.Activate().IsSuccess);
            await using var scope = services.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            using var access = sp.GetRequiredService<ITenantScope>().Enter(tenant.Id);
            var writer = sp.GetRequiredService<StoredFileWriter>();
            var work = sp.GetRequiredService<IUnitOfWork>();
            var key = Guid.NewGuid().ToString("N");
            var file = await work.ExecuteInTransactionAsync(_ =>
            {
                sp.GetRequiredService<ApplicationDbContext>().Tenants.Add(tenant);
                return Task.FromResult(Result.Success(writer.Add(new VerifiedFile("forms:record", key, null,
                    "file.pdf", "application/pdf", 1, new string('a', 64), null, null, tenant.Id)).Id));
            }, CommitPolicy.OnSuccess, ct);
            Assert.True((await work.ExecuteInTransactionAsync(async token =>
            {
                await writer.ReleaseAsync([file.Value], token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct)).IsSuccess);
            await using var message = db.CreateCommand("""
                SELECT e.event_id FROM dispatch.dispatch_events e JOIN dispatch.file_members m USING(origin,event_id,revision)
                WHERE m.file_id=$1 AND e.tenant_id=$2
                """);
            message.Parameters.AddWithValue(file.Value);
            message.Parameters.AddWithValue(tenant.Id);
            return (Assert.IsType<Guid>(await message.ExecuteScalarAsync(ct)), key);
        }
    }

    private sealed class FailingStore : IFileStore
    {
        internal Func<string, CancellationToken, Task>? WaitForStorage { get; set; }
        internal Action<string, CancellationToken>? BeforeDelete { get; set; }
        internal HashSet<string> Blocked { get; } = [];
        internal Dictionary<string, int> Calls { get; } = [];

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
        {
            Calls[storageKey] = Calls.GetValueOrDefault(storageKey) + 1;
            BeforeDelete?.Invoke(storageKey, cancellationToken);
            if (Blocked.Contains(storageKey)) throw new IOException("Simulated storage failure.");
            return WaitForStorage?.Invoke(storageKey, cancellationToken) ?? Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Cutover_cannot_overtake_an_uncommitted_writer_and_rollback_discards_its_choice()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var writer = services.GetRequiredService<StoredFileWriter>();
        var uow = services.GetRequiredService<IUnitOfWork>();
        var file = await uow.ExecuteInTransactionAsync(_ => Task.FromResult(Result.Success(writer.Add(
            new VerifiedFile("probe", Guid.NewGuid().ToString("N"), null, "probe.bin", "application/octet-stream",
                1, new string('a', 64), null, null, null)).Id)), CommitPolicy.OnSuccess, ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.ExecuteInTransactionAsync(async token =>
        {
            await writer.ReleaseAsync([file.Value], token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct));
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        foreach (var generation in new[] { 2, 4 })
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() => uow.ExecuteInTransactionAsync<Result>(async token =>
            {
                await writer.ReleaseAsync([file.Value], token);
                await using var other = admin.CreateCommand("SELECT FROM dispatch.routes WHERE family='files' FOR UPDATE NOWAIT");
                var error = await Assert.ThrowsAsync<PostgresException>(() => other.ExecuteNonQueryAsync(token));
                Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
                throw new OperationCanceledException("abort writer");
            }, CommitPolicy.OnSuccess, ct));
            Assert.Equal(1, await SwitchAsync(admin, generation, ct));
            Assert.Equal(0, await SwitchAsync(admin, generation, ct));
            Assert.Equal(1, await SwitchAsync(admin, generation + 1, ct));
        }

        await using var count = admin.CreateCommand("""
            SELECT (SELECT count(*) FROM platform."PlatformStoredFiles" WHERE "ReleasedAtUtc" IS NOT NULL) + (SELECT count(*) FROM dispatch.dispatch_events)
                + (SELECT count(*) FROM messaging.wolverine_outgoing_envelopes)
                + (SELECT count(*) FROM messaging.wolverine_incoming_envelopes WHERE message_type='files.delete-stored-files')
            """);
        Assert.Equal(0L, await count.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task Pausing_the_route_preserves_published_and_unpublished_deletions_across_replicas()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var ct = stop.Token;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(ApiFactory.RemoveHostedServices));
        await using var replica = app.WithWebHostBuilder(b => b.ConfigureTestServices(ApiFactory.RemoveHostedServices));
        var services = host.Services;
        var peer = replica.Services;
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        var (publisherDb, receiverDb) = await CreateRolesAsync(app, ct);

        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

        stop.CancelAfter(TimeSpan.FromSeconds(90));
        var metrics = new DispatchMetrics(services.GetRequiredService<IMeterFactory>());
        var clock = TimeProvider.System;
        await using var database = NpgsqlDataSource.Create(DatabaseConnections.DispatchReceiver(receiverDb));
        var receiver = new DispatchReceiver(database,
            new DispatchMessageReader(services.GetRequiredService<QueuedMessageCatalog>()),
            services.GetRequiredService<QueuedMessageRunner>(), clock, services.GetRequiredService<IOptions<QueueOptions>>());
        var publisher = new DispatchPublisher(publisherDb, "local", factory, clock, metrics);
        using var firstPublisher = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var publishing = publisher.RunAsync(firstPublisher.Token);
        var consuming = Task.CompletedTask;
        try
        {
            Assert.Equal(1, await SwitchAsync(admin, 1, ct));
            var rabbit = await ReleaseAsync(peer, TimeSpan.FromSeconds(4), ct);
            await WaitForAsync(admin, "SELECT published_at IS NOT NULL FROM dispatch.dispatch_events", publishing, ct);
            // Pausar con una entrega confirmada por el broker y otra todavía en PostgreSQL.
            await firstPublisher.CancelAsync();
            await publishing;
            var pending = await ReleaseAsync(services, TimeSpan.Zero, ct);
            await AssertReadOnlyAsync(database, publisherDb, ct);
            Assert.Equal(1, await SwitchAsync(admin, 2, ct));
            await AssertFileAsync(services, rabbit, true, ct);
            await AssertFileAsync(services, pending, true, ct);
            publishing = publisher.RunAsync(ct);
            await WaitForAsync(admin, """
                SELECT count(*)=2 AND bool_and(published_at IS NOT NULL) AND count(DISTINCT published_by)=2
                FROM dispatch.dispatch_events
                """, publishing, ct);
            var consumer = new DispatchSubscription(factory, metrics, clock);
            consuming = consumer.RunAsync("local", "files", 2, receiver.ReceiveAsync, ct);
            await WaitForAsync(admin, "SELECT count(*)=2 AND bool_and(status='done') FROM dispatch.dispatch_effects", consuming, ct);
            await AssertFileAsync(services, rabbit, false, ct);
            await AssertFileAsync(services, pending, false, ct);
            await VerifyEffectsAsync(admin, rabbit, pending, ct);
            Assert.Equal(0u, await channel.MessageCountAsync("failed.files", ct));
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(publishing, consuming);
        }
    }

    [Fact]
    public async Task Two_replicas_route_batches_in_one_scope_and_rescue_only_the_failed_revision_after_reversal()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        await using var peer = app.WithWebHostBuilder(_ => { });
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));

        var tenant = Tenant.CreateBusiness("File routing", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        await using var first = app.Services.CreateAsyncScope();
        var services = first.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var writer = services.GetRequiredService<StoredFileWriter>();
        var uow = services.GetRequiredService<IUnitOfWork>();
        var created = await uow.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Tenants.Add(tenant);
            return Task.FromResult(Result.Success(Enumerable.Range(0, StoredFileCleanupPolicy.BatchSize + 1)
                .Select(_ => writer.Add(new VerifiedFile("forms:record", Guid.NewGuid().ToString("N"), null,
                    "file.pdf", "application/pdf", 1, new string('a', 64), null, null, tenant.Id)).Id).ToArray()));
        }, CommitPolicy.OnSuccess, ct);
        var ids = created.Value;
        await using var second = peer.Services.CreateAsyncScope();
        var other = second.ServiceProvider;
        var otherQueue = other.GetRequiredService<IMessageQueue>();
        var message = new DeleteStoredFiles(tenant.Id, [ids[0]]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => otherQueue.SendAsync(message, ct));
        using var otherAccess = other.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => otherQueue.SendAsync(message, ct));
        var otherUow = other.GetRequiredService<IUnitOfWork>();

        // Ambas copias compiten por los mismos archivos. Solo la que los libera debe producir.
        async Task ReleaseAsync(IServiceProvider provider)
        {
            var result = await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                await provider.GetRequiredService<StoredFileWriter>().ReleaseAsync(ids, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(result.IsSuccess);
        }
        await Task.WhenAll(ReleaseAsync(services), ReleaseAsync(other));
        Assert.True((await otherUow.ExecuteInTransactionAsync(async token =>
        {
            await otherQueue.SendAsync(message, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct)).IsSuccess);
        await using var batch = admin.CreateCommand("""
            SELECT count(DISTINCT e.event_id)=2 AND count(*)=cardinality($1)
              AND count(DISTINCT m.file_id)=cardinality($1) AND max(e.file_count)=100 AND min(e.file_count)=1
              AND bool_and(m.file_id=ANY($1) AND e.tenant_id=$2 AND e.revision=1 AND e.route_generation=2
                  AND (convert_from(e.payload,'UTF8')::jsonb->'FileIds') ? m.file_id::text)
            FROM dispatch.dispatch_events e JOIN dispatch.file_members m USING(origin,revision,event_id)
            """);
        batch.Parameters.AddWithValue(ids);
        batch.Parameters.AddWithValue(tenant.Id);
        Assert.Equal(true, await batch.ExecuteScalarAsync(ct));

        // Simular el agotamiento de una sola entrega. El resto sigue pendiente al pausar la ruta.
        Assert.Equal(1, await SwitchAsync(admin, 2, ct));
        await using var fail = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,resolved_at)
            SELECT origin,effect_key,revision,tenant_id,'failed',clock_timestamp()
            FROM dispatch.dispatch_events WHERE file_count=1 RETURNING effect_key
            """);
        var failedId = Assert.IsType<Guid>(await fail.ExecuteScalarAsync(ct));
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddHours(2);
        Assert.True((await otherUow.ExecuteInTransactionAsync(async token =>
        {
            var repo = other.GetRequiredService<IStoredFileRepository>();
            var page = await repo.ClaimReleasedPageAsync(nowUtc.AddHours(-1), nowUtc, token);
            Assert.Equal(failedId, Assert.Single(page).Id);
            await otherQueue.SendAsync(new DeleteStoredFiles(tenant.Id, [failedId]), token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct)).IsSuccess);
        await using var retry = admin.CreateCommand("""
            SELECT count(*)=1 AND bool_and(effect_key=$1 AND revision=2 AND route_generation=2)
            FROM dispatch.dispatch_events WHERE revision>1
            """);
        retry.Parameters.AddWithValue(failedId);
        Assert.Equal(true, await retry.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task Rescue_and_route_do_not_disclose_another_organizations_pending_file()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false, ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var file = Guid.NewGuid();
        await using var seed = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,
                queue,payload,tenant_id,route_generation)
            VALUES(gen_random_uuid(),'local',$1,1,'files.delete-stored-files',1,'files',
                convert_to(jsonb_build_object('TenantId',$2,'FileIds',ARRAY[$1])::text,'UTF8'),$2,2)
            """);
        seed.Parameters.AddWithValue(file);
        seed.Parameters.AddWithValue(owner);
        await seed.ExecuteNonQueryAsync(ct);

        await using var own = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, owner, ct);
        await using var check = new NpgsqlCommand("SELECT messaging.can_rescue_file($1,$2)", own);
        check.Parameters.AddWithValue(file);
        check.Parameters.AddWithValue(owner);
        Assert.Equal(false, await check.ExecuteScalarAsync(ct));
        await using var runtime = await RuntimeRoleConnection.OpenAsync(app.RuntimeConnectionString, other, ct);
        await using var compare = new NpgsqlCommand("""
            SELECT messaging.can_rescue_file($1,$2) = messaging.can_rescue_file(gen_random_uuid(),$2)
                AND NOT messaging.can_rescue_file($1,$3)
            """, runtime);
        compare.Parameters.AddWithValue(file);
        compare.Parameters.AddWithValue(other);
        compare.Parameters.AddWithValue(owner);
        Assert.Equal(true, await compare.ExecuteScalarAsync(ct));
        foreach (var scope in new[] { owner, other })
        {
            await using var send = new NpgsqlCommand("SELECT messaging.route_files(ARRAY[$1],$2,interval '0')", runtime);
            send.Parameters.AddWithValue(file);
            send.Parameters.AddWithValue(scope);
            var denied = await Assert.ThrowsAsync<PostgresException>(() => send.ExecuteScalarAsync(ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, denied.SqlState);
        }
    }

    [Fact]
    public async Task Api_hosts_file_transport_and_drains_after_pause_until_shutdown()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await using (var host = app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FileDispatch:Enabled", "true");
            builder.UseSetting("FileDispatch:Origin", "local");
            builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
            builder.UseSetting("ConnectionStrings:file-publisher", publisher);
            builder.UseSetting("ConnectionStrings:file-receiver", receiver);
        }))
        {
            var services = host.Services;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            var token = timeout.Token;
            Assert.Single(services.GetServices<Microsoft.Extensions.Hosting.IHostedService>(),
                service => service.GetType().Name == "DispatchHost");
            Assert.Equal(1, await SwitchAsync(admin, 1, token));
            var first = await ReleaseAsync(services, TimeSpan.Zero, token);
            var delayed = await ReleaseAsync(services, TimeSpan.FromSeconds(3), token);
            await WaitForAsync(admin, "SELECT count(*)=2 FROM dispatch.dispatch_events WHERE published_at IS NOT NULL", null, token);
            Assert.Equal(1, await SwitchAsync(admin, 2, token));
            await WaitForAsync(admin, "SELECT count(*)=2 FROM dispatch.dispatch_effects WHERE status='done'", null, token);
            await AssertFileAsync(services, first, false, token);
            await AssertFileAsync(services, delayed, false, token);
            Assert.Equal(1u, await channel.ConsumerCountAsync("dispatch.files", token));
        }
        // El host ya cerró su conexión, pero el broker saca al consumidor de la cola un instante después de confirmar ese
        // cierre. Si el host la hubiera dejado abierta, el consumidor no se iría y esta espera vencería.
        using var removal = CancellationTokenSource.CreateLinkedTokenSource(ct);
        removal.CancelAfter(TimeSpan.FromSeconds(30));
        while (await channel.ConsumerCountAsync("dispatch.files", removal.Token) != 0)
            await Task.Delay(50, removal.Token);
        Assert.Equal(0u, await channel.MessageCountAsync("failed.files", ct));
    }

    private static async Task InstallOriginAsync(NpgsqlDataSource admin, CancellationToken ct)
    {
        await using var command = admin.CreateCommand("INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local')");
        await command.ExecuteNonQueryAsync(ct);
    }

    [Fact]
    public async Task Empty_replacement_broker_recovers_only_selected_open_file_events_after_reversal()
    {
        var test = TestContext.Current.CancellationToken;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(ApiFactory.RemoveHostedServices));
        var services = host.Services;
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, test);
        var (publisherDb, receiverDb) = await CreateRolesAsync(app, test);
        var metrics = new DispatchMetrics(services.GetRequiredService<IMeterFactory>());
        await using var db = NpgsqlDataSource.Create(DatabaseConnections.DispatchReceiver(receiverDb));
        var receiver = new DispatchReceiver(db, new DispatchMessageReader(services.GetRequiredService<QueuedMessageCatalog>()),
            services.GetRequiredService<QueuedMessageRunner>(), TimeProvider.System, services.GetRequiredService<IOptions<QueueOptions>>());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(test);
        stop.CancelAfter(TimeSpan.FromSeconds(120));
        var ct = stop.Token;
        Assert.Equal(1, await SwitchAsync(admin, 1, ct));
        var samples = new List<Sample>();
        for (var i = 0; i < 6; i++) samples.Add(await ReleaseAsync(services, TimeSpan.Zero, ct));
        var ids = new List<Guid>();
        foreach (var sample in samples)
        {
            await using var member = admin.CreateCommand("SELECT event_id FROM dispatch.file_members WHERE file_id=$1");
            member.Parameters.AddWithValue(sample.Id);
            ids.Add(Assert.IsType<Guid>(await member.ExecuteScalarAsync(ct)));
        }
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using (var lost = BuildBroker(password))
        {
            var old = await StartBrokerAsync(lost, password, ct);
            using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var sending = new DispatchPublisher(publisherDb, "local", old, TimeProvider.System, metrics).RunAsync(first.Token);
            try
            {
                await WaitForAsync(admin, "SELECT count(*)=6 FROM dispatch.dispatch_events WHERE published_at IS NOT NULL", sending, ct);
                Assert.Equal(1, await SwitchAsync(admin, 2, ct));
                await Assert.ThrowsAsync<PostgresException>(() => RecoverAsync([ids[0]]));
            }
            finally
            {
                await first.CancelAsync();
                await sending;
            }
        }

        // PostgreSQL conserva seis confirmaciones, pero ya no existe el contenedor que las emitió.
        await using var seed = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,status,not_before,resolved_at,attempt_token,lease_expires_at)
            SELECT e.origin,e.effect_key,e.revision,s.status,
                CASE WHEN s.status='ready' THEN clock_timestamp()+interval '4 seconds' END,
                CASE WHEN s.status IN ('done','failed') THEN clock_timestamp() END,
                CASE WHEN s.status='sending' THEN gen_random_uuid() END,
                CASE WHEN s.status='sending' THEN clock_timestamp()+interval '1 hour' END
            FROM unnest($1::uuid[],ARRAY['ready','review','failed','done','sending']) s(id,status)
            JOIN dispatch.dispatch_events e ON e.event_id=s.id
            """);
        seed.Parameters.AddWithValue(ids.Skip(1).ToArray());
        Assert.Equal(5, await seed.ExecuteNonQueryAsync(ct));

        await using var replacement = BuildBroker(password);
        var fresh = await StartBrokerAsync(replacement, password, ct);
        await using var connection = await fresh.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        Assert.Null(await channel.BasicGetAsync("dispatch.files", true, ct));
        foreach (var blocked in ids.Skip(2))
            await Assert.ThrowsAsync<PostgresException>(() => RecoverAsync([ids[0], blocked]));
        await Assert.ThrowsAsync<PostgresException>(() => RecoverAsync([ids[0]], 1));
        await using var pending = admin.CreateCommand("SELECT count(*) FROM dispatch.dispatch_events WHERE published_at IS NULL");
        Assert.Equal(0L, await pending.ExecuteScalarAsync(ct));
        await RecoverAsync([ids[0], ids[1]]);
        Assert.Equal(2L, await pending.ExecuteScalarAsync(ct));
        await Assert.ThrowsAsync<PostgresException>(() => RecoverAsync([ids[0]]));
        var publishing = new DispatchPublisher(publisherDb, "local", fresh, TimeProvider.System, metrics).RunAsync(ct);
        var consuming = new DispatchSubscription(fresh, metrics, TimeProvider.System)
            .RunAsync("local", "files", 2, receiver.ReceiveAsync, ct);
        try
        {
            await WaitForAsync(admin, """
                SELECT count(*)=2 FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
                WHERE e.published_by=2 AND e.attempts=2 AND f.status='done' AND f.attempts=1
                """, consuming, ct);
            for (var i = 0; i < samples.Count; i++) await AssertFileAsync(services, samples[i], i >= 2, ct);
            Assert.Equal(0u, await channel.MessageCountAsync("failed.files", ct));
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(publishing, consuming);
        }

        async Task RecoverAsync(Guid[] selected, int offset = 0)
        {
            await using var session = await admin.OpenConnectionAsync(ct);
            await using var tx = await session.BeginTransactionAsync(ct);
            await using var manifest = new NpgsqlCommand("""
                CREATE TEMP TABLE files_to_recover ON COMMIT DROP AS
                SELECT origin,lineage_id,generation+$2 AS generation,unnest($1::uuid[]) AS event_id
                FROM dispatch.dispatch_owner WHERE origin='local'
                """, session);
            manifest.Parameters.AddWithValue(selected);
            manifest.Parameters.AddWithValue(offset);
            await manifest.ExecuteNonQueryAsync(ct);
            var script = Path.Combine(AppContext.BaseDirectory, "despliegue", "recuperar-archivos.sql");
            await using var recovery = new NpgsqlCommand(await File.ReadAllTextAsync(script, ct), session);
            await recovery.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
    }

    private static DotNet.Testcontainers.Containers.IContainer BuildBroker(string password) =>
        new ContainerBuilder("rabbitmq:4.4")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "files")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", password)
            .WithPortBinding(5672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete")).Build();

    private static async Task<ConnectionFactory> StartBrokerAsync(
        DotNet.Testcontainers.Containers.IContainer broker, string password, CancellationToken ct)
    {
        await broker.StartAsync(ct);
        var factory = new ConnectionFactory
        {
            AutomaticRecoveryEnabled = false,
            UserName = "files",
            Password = password,
            HostName = broker.Hostname,
            Port = broker.GetMappedPublicPort(5672)
        };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await channel.QueueDeclareAsync("failed.files", true, false, false,
            new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
        await channel.QueueDeclareAsync("dispatch.files", true, false, false, new Dictionary<string, object?>
        {
            ["x-queue-type"] = "quorum",
            ["x-overflow"] = "reject-publish",
            ["x-dead-letter-exchange"] = "",
            ["x-dead-letter-routing-key"] = "failed.files",
            ["x-dead-letter-strategy"] = "at-least-once"
        }, cancellationToken: ct);
        return factory;
    }

    private sealed record Sample(Guid Id, string Key);

    private static async Task<Sample> ReleaseAsync(IServiceProvider services, TimeSpan delay, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var uow = provider.GetRequiredService<IUnitOfWork>();
        var repo = provider.GetRequiredService<IStoredFileRepository>();
        var clock = provider.GetRequiredService<TimeProvider>();
        var store = provider.GetRequiredService<IFileStore>();
        var queue = provider.GetRequiredService<IMessageQueue>();
        var data = RandomNumberGenerator.GetBytes(32);
        using var stream = new MemoryStream(data);
        var blob = await store.PutAsync(new FileObject(Guid.NewGuid(), "application/octet-stream", data.Length), stream, ct);
        var file = PlatformStoredFile.Create(new StoredFileData("probe", blob.StorageKey, null, "probe.bin",
            "application/octet-stream", data.Length, Convert.ToHexString(SHA256.HashData(data)), null, null), clock.GetUtcNow().UtcDateTime);
        var created = await uow.ExecuteInTransactionAsync(_ =>
        {
            repo.Add(file);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(created.IsSuccess);
        var released = await uow.ExecuteInTransactionAsync(async token =>
        {
            var ids = await repo.MarkReleasedAsync([file.Id], clock.GetUtcNow().UtcDateTime, token);
            Assert.Equal(file.Id, Assert.Single(ids));
            await queue.SendAsync(new DeleteStoredFiles(null, ids), delay, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(released.IsSuccess);
        return new Sample(file.Id, blob.StorageKey);
    }

    private static async Task AssertFileAsync(IServiceProvider services, Sample sample, bool present, CancellationToken ct)
    {
        await using var scope = services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IFileStore>();
        await using var stream = await store.OpenReadAsync(sample.Key, ct);
        Assert.Equal(present, stream is not null);
    }

    private static async Task WaitForAsync(NpgsqlDataSource db, string query, Task? worker, CancellationToken ct)
    {
        // Observador acotado de la prueba. No despierta ni publica encargos.
        await using var check = db.CreateCommand(query);
        while (await check.ExecuteScalarAsync(ct) is not true)
        {
            if (worker is { IsCompleted: true })
            {
                await worker;
                throw new InvalidOperationException("The transport stopped before finishing the work.");
            }
            await Task.Delay(100, ct);
        }
    }

    private static async Task AssertReadOnlyAsync(NpgsqlDataSource receiver, string publisherDb, CancellationToken ct)
    {
        await using var publisher = NpgsqlDataSource.Create(publisherDb);
        await using var read = publisher.CreateCommand("SELECT payload FROM dispatch.dispatch_events");
        var denied = await Assert.ThrowsAsync<PostgresException>(() => read.ExecuteScalarAsync(ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        foreach (var sql in new[]
        {
            "UPDATE dispatch.dispatch_owner SET generation=generation+1",
            "UPDATE dispatch.dispatch_events SET attempts=attempts+1"
        })
        {
            await using var write = receiver.CreateCommand(sql);
            var error = await Assert.ThrowsAsync<PostgresException>(() => write.ExecuteNonQueryAsync(ct));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        }
    }

    private static async Task VerifyEffectsAsync(NpgsqlDataSource db, Sample rabbit, Sample pending, CancellationToken ct)
    {
        await using var state = db.CreateCommand("""
            SELECT (SELECT generation=3 AND NOT rabbit FROM dispatch.routes WHERE family='files')
              AND (SELECT count(*)=2 AND bool_and(effect_key=ANY($1) AND attempts=1 AND published_at IS NOT NULL AND route_generation=2)
                   FROM dispatch.dispatch_events)
              AND (SELECT count(*)=2 AND bool_and(effect_key=ANY($1) AND status='done' AND attempts=1)
                   FROM dispatch.dispatch_effects)
              AND NOT EXISTS (SELECT FROM platform."PlatformStoredFiles" WHERE "Id"=ANY($1))
              AND NOT EXISTS (SELECT FROM messaging.wolverine_dead_letters)
              AND NOT EXISTS (SELECT FROM messaging.wolverine_incoming_envelopes
                   WHERE message_type='files.delete-stored-files')
            """);
        state.Parameters.AddWithValue(new[] { rabbit.Id, pending.Id });
        Assert.Equal(true, await state.ExecuteScalarAsync(ct));
    }

    private static async Task<(string Publisher, string Receiver)> CreateRolesAsync(ApiFactory app, CancellationToken ct)
    {
        var publisher = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var receiver = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var database = new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString) { Database = app.DatabaseName };
        await using var setup = new NpgsqlConnection(database.ConnectionString);
        await setup.OpenAsync(ct);
        // Solo en el contenedor propio. Los secretos son cadenas hexadecimales generadas para esta prueba.
        await using var command = new NpgsqlCommand($"""
            CREATE ROLE file_publisher LOGIN PASSWORD '{publisher}';
            CREATE ROLE file_receiver LOGIN PASSWORD '{receiver}';
            GRANT USAGE ON SCHEMA dispatch TO file_publisher, file_receiver;
            GRANT SELECT ON dispatch.dispatch_owner TO file_publisher, file_receiver;
            GRANT SELECT ON dispatch.dispatch_events TO file_receiver;
            GRANT SELECT ON dispatch.file_members TO file_receiver;
            GRANT SELECT(origin,event_id,contract,queue,delivery_at,inserted_at,fairness_key,attempts,published_at,quarantined,retry_at)
                ON dispatch.dispatch_events TO file_publisher;
            GRANT UPDATE(generation) ON dispatch.dispatch_owner TO file_publisher;
            GRANT UPDATE(published_at,published_by,attempts,last_error,quarantined,retry_at)
                ON dispatch.dispatch_events TO file_publisher;
            GRANT SELECT, INSERT, UPDATE ON dispatch.dispatch_effects TO file_receiver;
            -- FOR SHARE requiere UPDATE en una columna. La política permite tomar el lock y deniega toda escritura.
            GRANT UPDATE(generation) ON dispatch.dispatch_owner TO file_receiver;
            GRANT UPDATE(attempts) ON dispatch.dispatch_events TO file_receiver;
            ALTER TABLE dispatch.dispatch_owner ENABLE ROW LEVEL SECURITY;
            ALTER TABLE dispatch.dispatch_events ENABLE ROW LEVEL SECURITY;
            CREATE POLICY readers ON dispatch.dispatch_owner FOR SELECT TO file_receiver,file_publisher USING (true);
            CREATE POLICY readers ON dispatch.dispatch_events FOR SELECT TO file_receiver,file_publisher USING (true);
            CREATE POLICY writer ON dispatch.dispatch_owner FOR UPDATE TO file_publisher USING (true);
            CREATE POLICY writer ON dispatch.dispatch_events FOR UPDATE TO file_publisher USING (true);
            CREATE POLICY locks ON dispatch.dispatch_owner FOR UPDATE TO file_receiver USING (true) WITH CHECK (false);
            CREATE POLICY locks ON dispatch.dispatch_events FOR UPDATE TO file_receiver USING (true) WITH CHECK (false);
            """, setup);
        await command.ExecuteNonQueryAsync(ct);
        string Login(string name, string password) =>
            new NpgsqlConnectionStringBuilder(app.AdminConnectionString) { Username = name, Password = password }.ConnectionString;
        return (Login("file_publisher", publisher), Login("file_receiver", receiver));
    }

    private static async Task<int> SwitchAsync(NpgsqlDataSource admin, int generation, CancellationToken ct)
    {
        await using var change = admin.CreateCommand("""
            UPDATE dispatch.routes SET generation = generation + 1, rabbit = NOT rabbit, origin = 'local'
            WHERE family='files' AND generation=$1
            """);
        change.Parameters.AddWithValue(generation);
        return await change.ExecuteNonQueryAsync(ct);
    }
}

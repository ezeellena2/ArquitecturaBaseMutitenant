using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using DotNet.Testcontainers.Builders;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed class FileTransportCutoverTests
{
    [Fact]
    public async Task Cutover_cannot_overtake_an_uncommitted_writer_and_rollback_discards_its_choice()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { BackgroundJobs = false };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using var create = admin.CreateCommand(FileCutoverProbe.Install);
        await create.ExecuteNonQueryAsync(ct);
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var queue = ActivatorUtilities.CreateInstance<FileCutoverProbe>(services);
        var uow = services.GetRequiredService<IUnitOfWork>();
        foreach (var generation in new[] { 1, 2 })
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() => uow.ExecuteInTransactionAsync<Result>(async token =>
            {
                await queue.SendAsync(new DeleteStoredFiles(null, [Guid.NewGuid()]), TimeSpan.Zero, token);
                await using var other = admin.CreateCommand("SELECT FROM dispatch.routes WHERE family='files' FOR UPDATE NOWAIT");
                var error = await Assert.ThrowsAsync<PostgresException>(() => other.ExecuteNonQueryAsync(token));
                Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
                throw new OperationCanceledException("abort writer");
            }, CommitPolicy.OnSuccess, ct));
            Assert.Equal(1, await SwitchAsync(admin, generation, ct));
            Assert.Equal(0, await SwitchAsync(admin, generation, ct));
        }

        await using var count = admin.CreateCommand("""
            SELECT (SELECT count(*) FROM dispatch.observed) + (SELECT count(*) FROM dispatch.dispatch_events)
                + (SELECT count(*) FROM messaging.wolverine_outgoing_envelopes)
                + (SELECT count(*) FROM messaging.wolverine_incoming_envelopes WHERE message_type='files.delete-stored-files')
            """);
        Assert.Equal(0L, await count.ExecuteScalarAsync(ct));
    }

    [Fact]
    public async Task Switching_to_RabbitMQ_and_back_leaves_each_pending_deletion_with_its_original_transport()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var ct = stop.Token;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureTestServices(ApiFactory.RemoveNonWolverineHostedServices));
        var services = host.Services;
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using var install = admin.CreateCommand(FileCutoverProbe.Install);
        await install.ExecuteNonQueryAsync(ct);
        var (publisherDb, receiverDb) = await CreateRolesAsync(app, ct);

        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = new ContainerBuilder("rabbitmq:4.4")
            .WithEnvironment("RABBITMQ_DEFAULT_USER", "files")
            .WithEnvironment("RABBITMQ_DEFAULT_PASS", password)
            .WithPortBinding(5672, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server startup complete")).Build();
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

        stop.CancelAfter(TimeSpan.FromSeconds(90));
        var metrics = new DispatchMetrics(services.GetRequiredService<IMeterFactory>());
        var clock = TimeProvider.System;
        await using var database = NpgsqlDataSource.Create(receiverDb);
        var receiver = new DispatchReceiver(database,
            new DispatchMessageReader(services.GetRequiredService<QueuedMessageCatalog>()),
            services.GetRequiredService<QueuedMessageRunner>(), clock, services.GetRequiredService<IOptions<QueueOptions>>());
        var publisher = new DispatchPublisher(publisherDb, "local", factory, clock, metrics);
        using var firstPublisher = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var publishing = publisher.RunAsync(firstPublisher.Token);
        var consuming = Task.CompletedTask;
        try
        {
            var initial = await ReleaseAsync(services, TimeSpan.FromSeconds(8), ct);
            Assert.Equal(1, await SwitchAsync(admin, 1, ct));
            await AssertFileAsync(services, initial, true, ct);
            var rabbit = await ReleaseAsync(services, TimeSpan.FromSeconds(4), ct);
            await WaitForAsync(admin, "SELECT published_at IS NOT NULL FROM dispatch.dispatch_events", publishing, ct);
            // Revertir con una entrega confirmada por el broker y otra todavía en PostgreSQL.
            await firstPublisher.CancelAsync();
            await publishing;
            var pending = await ReleaseAsync(services, TimeSpan.Zero, ct);
            await AssertReadOnlyAsync(database, publisherDb, ct);
            Assert.Equal(1, await SwitchAsync(admin, 2, ct));
            var restored = await ReleaseAsync(services, TimeSpan.Zero, ct);
            await WaitForAsync(admin, """
                SELECT count(*)=2 AND bool_and(status='Handled') FROM messaging.wolverine_incoming_envelopes
                WHERE message_type='files.delete-stored-files'
                """, null, ct);
            await AssertFileAsync(services, rabbit, true, ct);
            await AssertFileAsync(services, pending, true, ct);
            await AssertFileAsync(services, initial, false, ct);
            await AssertFileAsync(services, restored, false, ct);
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
            await VerifyEffectsAsync(admin, initial, rabbit, pending, restored, ct);
            Assert.Equal(0u, await channel.MessageCountAsync("failed.files", ct));
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(publishing, consuming);
        }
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
        var queue = ActivatorUtilities.CreateInstance<FileCutoverProbe>(provider);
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

    private static async Task VerifyEffectsAsync(NpgsqlDataSource db, Sample initial, Sample rabbit, Sample pending,
        Sample restored, CancellationToken ct)
    {
        await using var state = db.CreateCommand("""
            SELECT (SELECT count(*)=4 AND bool_and((generation=1 AND file_id=$3)
                      OR (generation=2 AND file_id=ANY($2)) OR (generation=3 AND file_id=$4)) FROM dispatch.observed)
              AND (SELECT count(*)=2 AND bool_and(effect_key=ANY($2) AND attempts=1 AND published_at IS NOT NULL)
                   FROM dispatch.dispatch_events)
              AND (SELECT count(*)=2 AND bool_and(effect_key=ANY($2) AND status='done' AND attempts=1)
                   FROM dispatch.dispatch_effects)
              AND NOT EXISTS (SELECT FROM platform."PlatformStoredFiles" WHERE "Id"=ANY($1))
              AND NOT EXISTS (SELECT FROM messaging.wolverine_dead_letters)
              AND (SELECT count(*)=2 AND bool_and(status='Handled') FROM messaging.wolverine_incoming_envelopes
                   WHERE message_type='files.delete-stored-files')
            """);
        state.Parameters.AddWithValue(new[] { initial.Id, rabbit.Id, pending.Id, restored.Id });
        state.Parameters.AddWithValue(new[] { rabbit.Id, pending.Id });
        state.Parameters.AddWithValue(initial.Id);
        state.Parameters.AddWithValue(restored.Id);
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
            UPDATE dispatch.routes SET generation = generation + 1, rabbit = NOT rabbit
            WHERE family='files' AND generation=$1
            """);
        change.Parameters.AddWithValue(generation);
        return await change.ExecuteNonQueryAsync(ct);
    }
}

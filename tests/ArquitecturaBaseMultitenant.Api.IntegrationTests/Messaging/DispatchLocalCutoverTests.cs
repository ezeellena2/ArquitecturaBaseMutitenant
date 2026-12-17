using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    [Fact]
    public void Local_cutover_registers_only_the_rabbitmq_transport()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Development,
            DisableDefaults = true
        });
        builder.Configuration["ConnectionStrings:appdb"] = "Host=localhost;Database=registration_probe;Username=mt_app";
        builder.Configuration["FileDispatch:Enabled"] = "true";
        builder.Configuration["FileDispatch:LocalCutover"] = "true";
        builder.Services.AddQueues(builder.Configuration, builder.Environment);

        Assert.DoesNotContain(typeof(QueuesRegistration).Assembly.GetReferencedAssemblies(),
            reference => reference.Name?.StartsWith("Wolverine", StringComparison.Ordinal) == true);
        Assert.Contains(builder.Services, x => x.ImplementationType == typeof(DispatchMessageQueue));
        Assert.Contains(builder.Services, x => x.ImplementationType == typeof(FileDispatchHost));
    }

    [Fact]
    public async Task Historical_work_blocks_startup_until_the_previous_version_finishes_draining()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        var catalog = app.Services.GetRequiredService<QueuedMessageCatalog>();
        await using var db = new NpgsqlConnection(app.AdminConnectionString);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var plan = new LocalQueueCutover(catalog);
        await plan.InspectAsync(db, ct);
        Assert.Empty(plan.Retired);

        await using var seed = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
            UPDATE dispatch.routes SET rabbit=true, generation=2, origin='local';
            INSERT INTO messaging.wolverine_queue_forms(id,body,message_type) VALUES(gen_random_uuid(),'','pending');
            INSERT INTO messaging.wolverine_queue_work_scheduled(id,body,message_type,execution_time)
                VALUES(gen_random_uuid(),'','scheduled',now()+interval '1 day');
            INSERT INTO messaging.wolverine_incoming_envelopes(id,body,message_type,status,owner_id)
                VALUES(gen_random_uuid(),'', @assistant,'Incoming',1), (gen_random_uuid(),'','old','Handled',0);
            INSERT INTO messaging.wolverine_dead_letters(id,body,message_type,archived_at,replayable)
                VALUES(gen_random_uuid(),'', @publication, now(), true);
            INSERT INTO messaging.wolverine_outgoing_envelopes(id,body,message_type,destination,owner_id)
                VALUES(gen_random_uuid(),'', @outbox,'pending',0);
            """, db);
        seed.Parameters.AddWithValue("assistant", catalog.All.First(x => x.Queue == "assistant").Identity);
        seed.Parameters.AddWithValue("outbox", catalog.All.First(x => x.Queue == "outbox").Identity);
        seed.Parameters.AddWithValue("publication", catalog.All.First(x => x.Queue == "formpublications").Identity);
        await seed.ExecuteNonQueryAsync(ct);
        await plan.InspectAsync(db, ct);
        Assert.Equal(["files", "whatsapp", "whatsappassistant", "whatsappinbound", "whatsapptranscription"],
            plan.Retired.Order(StringComparer.Ordinal));

        await using var scheduled = new NpgsqlCommand("""
            INSERT INTO messaging.wolverine_queue_files_scheduled(id,body,message_type,execution_time)
            VALUES(gen_random_uuid(),'','files.delete-stored-files',now()+interval '1 day');
            INSERT INTO messaging.wolverine_queue_whatsapp_scheduled(id,body,message_type,execution_time)
            VALUES(gen_random_uuid(),'','whatsapp.trigger-broadcast',now()+interval '1 day')
            """, db);
        await scheduled.ExecuteNonQueryAsync(ct);
        await plan.InspectAsync(db, ct);
        Assert.DoesNotContain("files", plan.Retired);
        Assert.DoesNotContain("whatsapp", plan.Retired);
        var strict = new LocalQueueCutover(catalog, rabbitOnly: true);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => strict.InspectAsync(db, ct));
        Assert.Contains("whatsapp", failure.Message, StringComparison.Ordinal);
        Assert.Contains("73e27ddeb", failure.Message, StringComparison.Ordinal);
        Assert.Empty(strict.Retired);

        await using var unknown = new NpgsqlCommand("""
            UPDATE messaging.wolverine_outgoing_envelopes SET message_type='unknown'
            """, db);
        await unknown.ExecuteNonQueryAsync(ct);
        await plan.InspectAsync(db, ct);
        Assert.Empty(plan.Retired);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task Local_cutover_only_activates_initial_routes_and_preserves_a_rollback()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = ApiFactory.WithOwnServer();
        await app.InitializeAsync();
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var settings = new FileDispatchSettings { Origin = "local", Broker = factory, Publisher = publisher, Receiver = receiver };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:postgres-bootstrap"] = app.BootstrapConnectionString
        }).Build();
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using var active = db.CreateCommand("""
            SELECT count(*) FROM dispatch.routes WHERE rabbit AND generation=2 AND origin='local'
            """);
        string[] queues = ["files", "work"];
        var cutover = new LocalQueueCutover(app.Services.GetRequiredService<QueuedMessageCatalog>());
        // Los roles pertenecen al servidor. Otra base del mismo servidor puede estar preparándolos.
        await using (var server = new NpgsqlConnection(app.BootstrapConnectionString))
        {
            await server.OpenAsync(ct);
            await using var transaction = await server.BeginTransactionAsync(ct);
            await using var gate = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('dispatch:setup',0))", server);
            await gate.ExecuteNonQueryAsync(ct);
            config["ConnectionStrings:postgres-bootstrap"] = new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString)
            {
                Options = "-c lock_timeout=500ms"
            }.ConnectionString;
            var blocked = await Assert.ThrowsAsync<PostgresException>(() =>
                FileDispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
        }
        config["ConnectionStrings:postgres-bootstrap"] = app.BootstrapConnectionString;
        await FileDispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct);
        Assert.Equal(0L, await active.ExecuteScalarAsync(ct));

        config["FileDispatch:LocalCutover"] = "true";
        var strict = new LocalQueueCutover(app.Services.GetRequiredService<QueuedMessageCatalog>(), rabbitOnly: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            FileDispatchDevelopment.PrepareAsync(settings, config, queues, strict, ct));
        Assert.Equal(0L, await active.ExecuteScalarAsync(ct));
        await FileDispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct);
        Assert.Equal(["files", "work"], cutover.Retired.Order(StringComparer.Ordinal));
        Assert.Equal(2L, await active.ExecuteScalarAsync(ct));
        await using var listener = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(publisher) { Pooling = false }.ConnectionString);
        await listener.OpenAsync(ct);
        await using var disconnect = new NpgsqlCommand("SHOW client_connection_check_interval", listener);
        Assert.Equal("30s", await disconnect.ExecuteScalarAsync(ct));
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "despliegue", "cambiar-ruta-cola.sql"), ct);
        await cutover.ProtectAsync(listener, ct);
        var denied = await Assert.ThrowsAsync<PostgresException>(() => ChangeRouteAsync(db, script, "work", 2, "pause", ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, denied.SqlState);
        await listener.CloseAsync();
        await WaitForRouteReleaseAsync(db, "work", ct);
        await ChangeRouteAsync(db, script, "work", 2, "pause", ct);
        await listener.OpenAsync(ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => cutover.ProtectAsync(listener, ct));
        await listener.CloseAsync();
        await FileDispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct);
        Assert.Equal(["files"], cutover.Retired);
        Assert.Equal(1L, await active.ExecuteScalarAsync(ct));
        await using var previous = db.CreateCommand("""
            SELECT NOT rabbit AND generation=3 AND origin='local' FROM dispatch.routes WHERE family='work'
            """);
        Assert.Equal(true, await previous.ExecuteScalarAsync(ct));

        // En la réplica manual los archivos se siguen procesando aunque la ruta work esté pausada.
        await using var host = app.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("FileDispatch:Enabled", "true");
            builder.UseSetting("FileDispatch:Origin", "local");
            builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
            builder.UseSetting("ConnectionStrings:file-publisher", publisher);
            builder.UseSetting("ConnectionStrings:file-receiver", receiver);
            builder.ConfigureTestServices(services => services.AddSingleton(cutover));
        });
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var sample = await ReleaseAsync(host.Services, TimeSpan.FromSeconds(1), timeout.Token);
        await WaitForAsync(db, """
            SELECT count(*)=1 FROM dispatch.file_history
            WHERE origin='local' AND contract='files.delete-stored-files' AND status='done'
            """, null, timeout.Token);
        await AssertFileAsync(host.Services, sample, false, ct);
    }
}

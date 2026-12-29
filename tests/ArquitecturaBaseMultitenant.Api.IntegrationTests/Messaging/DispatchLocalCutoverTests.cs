using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    // Una prueba con menos familias declara solo sus contratos. Siempre se exige el catálogo completo.
    private sealed class TestFamilies(QueuedMessageCatalog catalog, string[] families) : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages => catalog.All.Where(x => families.Contains(x.Queue));
    }

    private static LocalQueueCutover CutoverFor(QueuedMessageCatalog catalog, params string[] families) =>
        new(new QueuedMessageCatalog([new TestFamilies(catalog, families)]));

    [Fact]
    public async Task Local_cutover_rejects_an_empty_catalog_before_connecting()
    {
        var cutover = new LocalQueueCutover(new QueuedMessageCatalog([]));
        await using var db = new NpgsqlConnection();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            cutover.InspectAsync(db, TestContext.Current.CancellationToken));
        Assert.Contains("No supported RabbitMQ routes", error.Message, StringComparison.Ordinal);
    }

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
        Assert.Contains(builder.Services, x => x.ImplementationType == typeof(DispatchHost));
    }

    [Fact]
    public async Task Historical_work_blocks_startup_until_the_previous_version_finishes_draining()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        var catalog = app.Services.GetRequiredService<QueuedMessageCatalog>();
        await using var db = new NpgsqlConnection(app.AdminConnectionString);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var plan = new LocalQueueCutover(catalog);
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.InspectAsync(db, ct));
        Assert.Empty(plan.ActiveFamilies);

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
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => plan.InspectAsync(db, ct));
        Assert.Contains("assistant, formpublications, forms, outbox, work.", blocked.Message, StringComparison.Ordinal);
        Assert.Empty(plan.ActiveFamilies);

        await using var scheduled = new NpgsqlCommand("""
            INSERT INTO messaging.wolverine_queue_files_scheduled(id,body,message_type,execution_time)
            VALUES(gen_random_uuid(),'','files.delete-stored-files',now()+interval '1 day');
            INSERT INTO messaging.wolverine_queue_whatsapp_scheduled(id,body,message_type,execution_time)
            VALUES(gen_random_uuid(),'','whatsapp.trigger-broadcast',now()+interval '1 day')
            """, db);
        await scheduled.ExecuteNonQueryAsync(ct);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => plan.InspectAsync(db, ct));
        Assert.Contains("files,", failure.Message, StringComparison.Ordinal);
        Assert.Contains("whatsapp,", failure.Message, StringComparison.Ordinal);
        Assert.Contains("73e27ddeb", failure.Message, StringComparison.Ordinal);
        Assert.Empty(plan.ActiveFamilies);

        await using var unknown = new NpgsqlCommand("""
            UPDATE messaging.wolverine_outgoing_envelopes SET message_type='unknown'
            """, db);
        await unknown.ExecuteNonQueryAsync(ct);
        var unrecognized = await Assert.ThrowsAsync<InvalidOperationException>(() => plan.InspectAsync(db, ct));
        Assert.Contains("whatsapptranscription", unrecognized.Message, StringComparison.Ordinal);
        Assert.Empty(plan.ActiveFamilies);
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "despliegue", "retirar-wolverine-local.sql"), ct);
        await using var retire = new NpgsqlCommand(script, db);
        var occupied = await Assert.ThrowsAsync<PostgresException>(() => retire.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, occupied.SqlState);
        await tx.RollbackAsync(ct);

        // En una base drenada se conserva el control de rutas aun sin las tablas históricas.
        await using var empty = await db.BeginTransactionAsync(ct);
        await retire.ExecuteNonQueryAsync(ct);
        await Assert.ThrowsAsync<InvalidOperationException>(() => plan.InspectAsync(db, ct));
        Assert.Empty(plan.ActiveFamilies);
        await using var activate = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local');
            UPDATE dispatch.routes SET rabbit=true, generation=2, origin='local';
            """, db);
        await activate.ExecuteNonQueryAsync(ct);
        await plan.InspectAsync(db, ct);
        var families = 10; // Incluye la cola de archivos.
        AddHelpdeskFamily(ref families);
        Assert.Equal(families, plan.ActiveFamilies.Count);
        await empty.RollbackAsync(ct);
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
        var settings = new RabbitMqDispatchSettings { Origin = "local", Broker = factory, Publisher = publisher, Receiver = receiver };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:postgres-bootstrap"] = app.BootstrapConnectionString
        }).Build();
        await using var db = NpgsqlDataSource.Create(app.AdminConnectionString);
        await using var active = db.CreateCommand("""
            SELECT count(*) FROM dispatch.routes WHERE rabbit AND generation=2 AND origin='local'
            """);
        string[] queues = ["files", "work"];
        var catalog = app.Services.GetRequiredService<QueuedMessageCatalog>();
        var cutover = CutoverFor(catalog, queues);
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
                DispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, blocked.SqlState);
        }
        config["ConnectionStrings:postgres-bootstrap"] = app.BootstrapConnectionString;
        await DispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct);
        Assert.Equal(0L, await active.ExecuteScalarAsync(ct));

        config["FileDispatch:LocalCutover"] = "true";
        var strict = new LocalQueueCutover(catalog);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DispatchDevelopment.PrepareAsync(settings, config, queues, strict, ct));
        Assert.Equal(0L, await active.ExecuteScalarAsync(ct));
        await DispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct);
        Assert.Equal(["files", "work"], cutover.ActiveFamilies.Order(StringComparer.Ordinal));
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
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct));
        Assert.Empty(cutover.ActiveFamilies);
        cutover = CutoverFor(catalog, "files");
        await using (var manual = await db.OpenConnectionAsync(ct))
            await cutover.InspectAsync(manual, ct);
        Assert.Equal(["files"], cutover.ActiveFamilies);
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

using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Wolverine.Runtime;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Local_cutover_registers_the_legacy_runtime_only_for_drain(bool drain)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Development,
            DisableDefaults = true
        });
        builder.Configuration["ConnectionStrings:appdb"] = "Host=localhost;Database=registration_probe;Username=mt_app";
        builder.Configuration["FileDispatch:Enabled"] = "true";
        builder.Configuration["FileDispatch:LocalCutover"] = "true";
        builder.Configuration["FileDispatch:DrainLegacy"] = drain.ToString();
        builder.Services.AddQueues(builder.Configuration, builder.Environment);

        Assert.Equal(drain, builder.Services.Any(x => x.ServiceType == typeof(IWolverineRuntime)));
        Assert.Equal(drain, builder.Services.Any(x => x.ServiceType == typeof(DeadLetterHealthSampler)));
        Assert.Equal(drain, builder.Services.Any(x => x.ServiceType == typeof(WolverineMessageQueue)));
        Assert.Contains(builder.Services, x => x.ImplementationType == typeof(DispatchMessageQueue));
        Assert.Contains(builder.Services, x => x.ImplementationType == typeof(FileDispatchHost));
    }

    [Fact]
    public async Task Local_listeners_stay_for_legacy_work_only_until_the_next_clean_start()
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
        Assert.Contains("DrainLegacy", failure.Message, StringComparison.Ordinal);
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
        var denied = await Assert.ThrowsAsync<PostgresException>(() => ChangeRouteAsync(db, script, "work", 2, "wolverine", ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, denied.SqlState);
        await listener.CloseAsync();
        await ChangeRouteAsync(db, script, "work", 2, "wolverine", ct);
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

        // La réplica reducida mantiene archivos en RabbitMQ aunque work haya vuelto a Wolverine.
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

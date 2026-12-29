using Microsoft.AspNetCore.Hosting;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    static partial void AddHelpdeskFamily(ref int families);
    static partial void EnableHelpdeskListener(IWebHostBuilder builder);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Other_families_share_the_publisher_and_drain_after_rollback_across_hosts(bool replaceBroker, bool reduced)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        await using var routes = admin.CreateCommand("SELECT count(*) FROM dispatch.routes WHERE NOT rabbit AND family<>'files'");
        var families = 9;
        AddHelpdeskFamily(ref families);
        Assert.Equal((long)families, await routes.ExecuteScalarAsync(ct));
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        var catalog = app.Services.GetRequiredService<QueuedMessageCatalog>();
        var definitions = catalog.All
            .Where(x => x.Queue != "files").ToArray();
        var queues = definitions.Select(x => x.Queue).Distinct().ToArray();
        var cutover = reduced ? CutoverFor(catalog, queues) : null;
        await DeclareQueuesAsync(channel, queues, ct);
        var observed = new ConcurrentQueue<Type>();
        await using var consumer = app.WithWebHostBuilder(builder =>
        {
            EnableHelpdeskListener(builder);
            builder.UseSetting("FileDispatch:Enabled", "true");
            builder.UseSetting("FileDispatch:Origin", "local");
            builder.UseSetting("FileDispatch:AdditionalQueues", string.Join(',', queues));
            builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
            builder.UseSetting("ConnectionStrings:file-publisher", publisher);
            builder.UseSetting("ConnectionStrings:file-receiver", receiver);
            builder.UseSetting("Forms:ActionWorkerEnabled", "true");
            builder.UseSetting("Forms:PublicationWorkerEnabled", "true");
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", "true");
            builder.UseSetting("Assistant:TurnWorkerEnabled", "true");
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.ConfigureTestServices(services =>
            {
                if (cutover is not null) services.AddSingleton(cutover);
                services.AddSingleton(observed);
                foreach (var entry in definitions)
                {
                    var service = typeof(IQueuedMessageConsumer<>).MakeGenericType(entry.MessageType);
                    services.RemoveAll(service);
                    services.AddScoped(service, typeof(ProbeConsumer<>).MakeGenericType(entry.MessageType));
                }
            });
        });

        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenant = Tenant.CreateBusiness("RabbitMQ", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        using var access = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
        var uow = services.GetRequiredService<IUnitOfWork>();
        var sender = services.GetRequiredService<IMessageQueue>();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "despliegue", "cambiar-ruta-cola.sql"), ct);
        if (reduced)
        {
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => uow.ExecuteInTransactionAsync(async token =>
            {
                await sender.SendAsync(new DrainOutbox(), token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
            Assert.Contains("73e27ddeb", failure.Message, StringComparison.Ordinal);
        }
        foreach (var queue in queues) await ChangeAsync(queue, 1, "rabbitmq");
        var replay = await Assert.ThrowsAsync<PostgresException>(() => ChangeAsync("outbox", 1, "rabbitmq"));
        Assert.Equal(PostgresErrorCodes.RaiseException, replay.SqlState);
        await Assert.ThrowsAsync<PostgresException>(() => ChangeAsync("files", 1, "rabbitmq"));
        await Assert.ThrowsAsync<OperationCanceledException>(() => uow.ExecuteInTransactionAsync<Result>(async token =>
        {
            await sender.SendAsync(new DrainOutbox(), token);
            throw new OperationCanceledException(token);
        }, CommitPolicy.OnSuccess, ct));
        await using var rolledBack = admin.CreateCommand("SELECT count(*) FROM dispatch.dispatch_events");
        Assert.Equal(0L, await rolledBack.ExecuteScalarAsync(ct));
        // Una variante recupera el aviso histórico por cuenta y la otra la operación individual.
        Guid? operationId = reduced ? Guid.NewGuid() : null;
        var result = await uow.ExecuteInTransactionAsync(async token =>
        {
            services.GetRequiredService<ApplicationDbContext>().Tenants.Add(tenant);
            foreach (var entry in definitions)
                await sender.SendAsync(SampleMessage(entry, tenant.Id, operationId), TimeSpan.FromSeconds(1), token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(result.IsSuccess);
        foreach (var queue in queues) await ChangeAsync(queue, 2, "pause");
        await using var count = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.dispatch_events
            WHERE route_generation=2 AND published_at IS NULL AND delivery_at IS NOT NULL
            """);
        Assert.Equal((long)definitions.Length, await count.ExecuteScalarAsync(ct));
        // Una copia tomó señales globales y turnos y murió antes de cerrarlas. Los envíos individuales
        // se reservan en sus propias tablas y no se deducen del resultado de este aviso.
        await using var abandon = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,attempt_token,lease_expires_at)
            SELECT origin,effect_key,revision,tenant_id,'sending',gen_random_uuid(),now()-interval '1 second'
            FROM dispatch.dispatch_events WHERE contract=ANY($1)
            """);
        var recoverable = definitions.Where(entry => entry.IsDrainSignal
            || typeof(IOrganizationTurnMessage).IsAssignableFrom(entry.MessageType)
            || entry.OnInterruption is QueuedMessageInterruption.Retry or QueuedMessageInterruption.RetryThenClose)
            .Select(entry => entry.Identity).ToArray();
        abandon.Parameters.AddWithValue(recoverable);
        Assert.Equal(recoverable.Length, await abandon.ExecuteNonQueryAsync(ct));
        if (replaceBroker)
        {
            Assert.Equal(families, queues.Length);
            await LoseAndRestoreAsync(admin, queues, definitions.Length, publisher, password,
                new DispatchMetrics(services.GetRequiredService<IMeterFactory>()), ct);
            await AssertRecoveredTemplateAsync(admin, catalog, tenant.Id, operationId, ct);
        }
        if (cutover is not null)
        {
            // El inventario de recuperación exige las rutas pausadas. Solo después de conciliar
            // se reactivan en una generación nueva y se inicia la copia con las nueve rutas protegidas.
            foreach (var queue in queues) await ChangeAsync(queue, 3, "rabbitmq");
            await using var db = await admin.OpenConnectionAsync(ct);
            await using var grant = new NpgsqlCommand("GRANT SELECT(family,origin,rabbit) ON dispatch.routes TO file_publisher", db);
            await grant.ExecuteNonQueryAsync(ct);
            await cutover.InspectAsync(db, ct);
            Assert.Equal(queues.Order(), cutover.ActiveFamilies.Order());
        }
        using var started = consumer.CreateClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        await WaitForAsync(admin, $"SELECT count(*)={definitions.Length} FROM dispatch.dispatch_effects WHERE status IN ('done','review','failed')", null, timeout.Token);
        await using var recovered = admin.CreateCommand("""
            SELECT array_agg(e.contract || '/' || f.status || '/' || f.attempts ORDER BY e.contract COLLATE "C")
            FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
            """);
        var expected = definitions.Select(entry => entry.Identity + "/done/" +
            (recoverable.Contains(entry.Identity, StringComparer.Ordinal) ? "2" : "1"));
        Assert.Equal(expected.Order(StringComparer.Ordinal), (string[])(await recovered.ExecuteScalarAsync(ct))!);
        Assert.Equal(definitions.Select(x => x.MessageType.Name).Order(), observed.Select(x => x.Name).Order());
        await using var attempts = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.dispatch_events
            WHERE attempts=$1 AND published_at IS NOT NULL AND route_generation=2 AND delivery_at IS NOT NULL
            """);
        attempts.Parameters.AddWithValue(replaceBroker ? 2 : 1);
        Assert.Equal((long)definitions.Length, await attempts.ExecuteScalarAsync(ct));
        foreach (var queue in queues)
        {
            Assert.Equal(1u, await channel.ConsumerCountAsync("dispatch." + queue, ct));
            Assert.Equal(0u, await channel.MessageCountAsync("failed." + queue, ct));
        }

        if (reduced)
            await Assert.ThrowsAsync<PostgresException>(() => ChangeAsync("outbox", 4, "pause"));

        Task ChangeAsync(string queue, int generation, string target) =>
            ChangeRouteAsync(admin, script, queue, generation, target, ct);
    }

    private static async Task ChangeRouteAsync(NpgsqlDataSource admin, string script, string queue,
        int generation, string target, CancellationToken ct)
    {
        await using var db = await admin.OpenConnectionAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await using var request = new NpgsqlCommand("""
            CREATE TEMP TABLE queue_cutover ON COMMIT DROP AS
            SELECT current_database() AS db, origin, lineage_id, $1 AS family, $2::bigint AS generation, $3 AS target
            FROM dispatch.dispatch_owner WHERE origin='local'
            """, db, tx);
        request.Parameters.AddWithValue(queue);
        request.Parameters.AddWithValue(generation);
        request.Parameters.AddWithValue(target);
        await request.ExecuteNonQueryAsync(ct);
        await using var apply = new NpgsqlCommand(script, db, tx);
        await apply.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static async Task ActivateRoutesAsync(NpgsqlDataSource admin, string[] queues, CancellationToken ct)
    {
        await using var activate = admin.CreateCommand("""
            UPDATE dispatch.routes SET rabbit=true, origin='local', generation=2 WHERE family=ANY($1) AND generation=1
            """);
        activate.Parameters.AddWithValue(queues);
        Assert.Equal(queues.Length, await activate.ExecuteNonQueryAsync(ct));
    }

    private static async Task DeclareQueuesAsync(RabbitMQ.Client.IChannel channel, string[] queues, CancellationToken ct)
    {
        foreach (var queue in queues)
        {
            await channel.QueueDeclareAsync("failed." + queue, true, false, false,
                new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
            await channel.QueueDeclareAsync("dispatch." + queue, true, false, false, new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-overflow"] = "reject-publish",
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = "failed." + queue,
                ["x-dead-letter-strategy"] = "at-least-once"
            }, cancellationToken: ct);
        }
    }

    private static IQueuedMessage SampleMessage(QueuedMessageDefinition entry, Guid tenantId, Guid? operationId)
    {
        if (entry.MessageType == typeof(SyncWhatsAppTemplates))
            return new SyncWhatsAppTemplates(tenantId, [Guid.NewGuid()]) { OperationId = operationId };
        var constructor = entry.MessageType.GetConstructors().Single();
        var values = constructor.GetParameters().Select(p =>
        {
            if (p.Name == "TenantId") return entry.RunsAsPlatform ? null : (object)tenantId;
            if (p.ParameterType == typeof(Guid) || p.ParameterType == typeof(Guid?)) return Guid.NewGuid();
            if (p.ParameterType == typeof(DateTime)) return DateTime.UnixEpoch;
            if (p.ParameterType == typeof(IReadOnlyList<Guid>)) return new[] { Guid.NewGuid() };
            return p.HasDefaultValue ? p.DefaultValue : Activator.CreateInstance(p.ParameterType);
        }).ToArray();
        return (IQueuedMessage)constructor.Invoke(values);
    }

    private sealed class ProbeConsumer<T>(ITenantContext scope, ConcurrentQueue<Type> observed) : IQueuedMessageConsumer<T>
        where T : class, IQueuedMessage
    {
        public Task<Result> ConsumeAsync(T message, CancellationToken ct)
        {
            Assert.Equal(message.TenantId, scope.TenantId);
            observed.Enqueue(typeof(T));
            return Task.FromResult(Result.Success());
        }
    }
}

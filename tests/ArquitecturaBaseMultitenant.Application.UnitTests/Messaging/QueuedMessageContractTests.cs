using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Wolverine;
using Wolverine.Postgresql;
using Wolverine.Postgresql.Transport;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Messaging;

/// <summary>
/// Comprueba el contrato neutral de mensajería y trabajos de fondo en Application (K1, ADR 0076): identidades estables,
/// colas dedicadas, mensajes de Plataforma, política de esperas crecientes, abandono optativo por defecto y validación
/// de opciones de conexiones e intervalos.
/// </summary>
public sealed class QueuedMessageContractTests
{
    [Theory]
    [InlineData("files.delete-stored-files")]
    [InlineData("whatsapp.download-chat-media")]
    [InlineData("whatsapp.resend-lost-flow-reply")]
    [InlineData("forms2.publish-v2")]
    public void Definition_accepts_lowercase_hyphenated_area_and_name(string identity)
    {
        var delays = new List<TimeSpan> { TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20) };

        var definition = QueuedMessageDefinition.For<SampleQueuedMessage>(identity, delays, requiresKeyRing: true);
        delays.Clear();

        Assert.Equal(typeof(SampleQueuedMessage), definition.MessageType);
        Assert.Equal(identity, definition.Identity);
        Assert.True(definition.RequiresKeyRing);
        Assert.False(definition.AllowsSystemRouting);
        Assert.False(definition.RunsAsPlatform);
        Assert.Equal(QueuedMessageDefinition.DefaultQueue, definition.Queue);
        Assert.Equal([TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)], definition.RetryDelays);

        var routed = QueuedMessageDefinition.For<SampleQueuedMessage>(identity, [TimeSpan.FromSeconds(5)], allowsSystemRouting: true);
        Assert.True(routed.AllowsSystemRouting);
    }

    [Theory]
    [InlineData("work")]
    [InlineData("assistant")]
    [InlineData("forms")]
    [InlineData("chat-media-v2")]
    public void Definition_accepts_runs_as_platform_and_valid_queue_names(string queue)
    {
        var definition = QueuedMessageDefinition.For<SampleQueuedMessage>(
            "assistant.execute-turn",
            [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)],
            requiresKeyRing: true,
            runsAsPlatform: true,
            queue: queue);

        Assert.True(definition.RunsAsPlatform);
        Assert.Equal(queue, definition.Queue);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Work")]
    [InlineData("mt_assistant")]
    [InlineData("assistant.turns")]
    [InlineData("-assistant")]
    [InlineData("assistant-")]
    [InlineData("1assistant")]
    [InlineData("a2345678901234567890123456789012345678")]
    public void Definition_rejects_malformed_or_overlong_queue_name(string queue)
    {
        Assert.False(QueuedMessageDefinition.IsValidQueueName(queue));
        Assert.Throws<ArgumentException>(() =>
            QueuedMessageDefinition.For<SampleQueuedMessage>(
                "assistant.execute-turn",
                [TimeSpan.FromSeconds(10)],
                queue: queue));
    }

    [Fact]
    public void Core_migration_queued_message_records_default_to_platform_null_tenant_id()
    {
        IQueuedMessage[] messages =
        [
            new DrainOutbox(),
            new NotifyAccountRecovery(),
        ];

        Assert.All(messages, message => Assert.Null(message.TenantId));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("files")]
    [InlineData("Files.delete-stored-files")]
    [InlineData("files.Delete")]
    [InlineData("files_area.delete")]
    [InlineData("files.delete_files")]
    [InlineData("files.delete.extra")]
    [InlineData("-files.delete")]
    [InlineData("files-.delete")]
    [InlineData("files.-delete")]
    [InlineData("files.delete-")]
    [InlineData("1files.delete")]
    [InlineData("files.1delete")]
    public void Definition_rejects_malformed_identity(string identity)
    {
        Assert.False(QueuedMessageDefinition.IsValidIdentity(identity));
        Assert.Throws<ArgumentException>(() =>
            QueuedMessageDefinition.For<SampleQueuedMessage>(identity, [TimeSpan.FromSeconds(5)]));
    }

    [Fact]
    public void Definition_allows_zero_retries_and_rejects_non_positive_delays()
    {
        var noRetry = QueuedMessageDefinition.For<SampleQueuedMessage>("files.delete-stored-files", []);
        Assert.Empty(noRetry.RetryDelays);
        Assert.False(noRetry.RequiresKeyRing);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QueuedMessageDefinition.For<SampleQueuedMessage>("files.delete-stored-files", [TimeSpan.Zero]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QueuedMessageDefinition.For<SampleQueuedMessage>("files.delete-stored-files", [TimeSpan.FromSeconds(-1)]));
    }

    [Fact]
    public void Doubling_delays_follow_adr_0075_schedule_up_to_max_and_total()
    {
        var delays = QueuedMessageDefinition.DoublingDelays(
            TimeSpan.FromSeconds(30),
            TimeSpan.FromHours(1),
            TimeSpan.FromDays(1));

        Assert.Equal(TimeSpan.FromSeconds(30), delays[0]);
        Assert.Equal(TimeSpan.FromMinutes(1), delays[1]);
        Assert.Equal(TimeSpan.FromMinutes(2), delays[2]);
        Assert.Equal(TimeSpan.FromMinutes(4), delays[3]);
        Assert.Equal(TimeSpan.FromMinutes(8), delays[4]);
        Assert.Equal(TimeSpan.FromMinutes(16), delays[5]);
        Assert.Equal(TimeSpan.FromMinutes(32), delays[6]);
        Assert.Equal(TimeSpan.FromHours(1), delays[7]);
        Assert.All(delays, delay => Assert.InRange(delay, TimeSpan.FromSeconds(30), TimeSpan.FromHours(1)));

        var totalSeconds = delays.Sum(delay => delay.TotalSeconds);
        var withoutLast = totalSeconds - delays[^1].TotalSeconds;
        Assert.True(totalSeconds >= TimeSpan.FromDays(1).TotalSeconds);
        Assert.True(withoutLast < TimeSpan.FromDays(1).TotalSeconds);
    }

    [Fact]
    public void Doubling_delays_reject_invalid_bounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QueuedMessageDefinition.DoublingDelays(TimeSpan.Zero, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            QueuedMessageDefinition.DoublingDelays(TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task Consumer_default_give_up_is_a_completed_no_op()
    {
        IQueuedMessageConsumer<SampleQueuedMessage> consumer = new MinimalConsumer();

        await consumer.GiveUpAsync(new SampleQueuedMessage(Guid.NewGuid()), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Background_options_bind_adr_0076_defaults_and_reject_invalid_ranges()
    {
        using var defaultsProvider = BuildProvider([]);
        var pools = defaultsProvider.GetRequiredService<IOptions<DatabasePoolOptions>>().Value;
        var queues = defaultsProvider.GetRequiredService<IOptions<QueueOptions>>().Value;
        var jobs = defaultsProvider.GetRequiredService<IOptions<ScheduledJobOptions>>().Value;

        Assert.Equal(10, pools.App);
        Assert.Equal(4, pools.Cache);
        Assert.Equal(4, pools.Messaging);
        Assert.Equal(2, pools.Jobs);
        Assert.Equal(1, pools.Health);

        Assert.Equal(QueueCodeGenerationMode.Static, queues.TypeLoadMode);
        Assert.Equal(4, queues.WorkParallelMessages);
        Assert.Equal(30, queues.FallbackPollSeconds);
        Assert.Equal(5, queues.ScheduledPollSeconds);
        Assert.Equal(60, queues.MetricsUpdateSeconds);
        Assert.Equal(30, queues.HealthCheckPollSeconds);
        Assert.Equal(30, queues.OrphanedSweepSeconds);
        Assert.Equal(60, queues.OutboxStaleSeconds);
        Assert.Equal(300, queues.UnknownMessageRetrySeconds);
        Assert.Equal(3600, queues.UnknownMessageMaxAgeSeconds);
        Assert.Equal(14, queues.DeadLetterRetentionDays);

        Assert.Equal(2, jobs.WorkerCount);
        Assert.Equal(30, jobs.QueuePollSeconds);
        Assert.Equal(15, jobs.SchedulePollSeconds);
        Assert.Equal(30, jobs.HeartbeatSeconds);
        Assert.Equal(30, jobs.CancellationCheckSeconds);
        Assert.Equal(300, jobs.ServerTimeoutSeconds);
        Assert.Equal(14, jobs.FailedRetentionDays);

        using var invalidPoolProvider = BuildProvider([new("Database:Pools:App", "0")]);
        Assert.Throws<OptionsValidationException>(() =>
            invalidPoolProvider.GetRequiredService<IOptions<DatabasePoolOptions>>().Value);

        using var invalidWorkParallelProvider = BuildProvider([new("Queues:WorkParallelMessages", "0")]);
        Assert.Throws<OptionsValidationException>(() =>
            invalidWorkParallelProvider.GetRequiredService<IOptions<QueueOptions>>().Value);

        using var invalidUnknownWindow = BuildProvider(
        [
            new("Queues:UnknownMessageRetrySeconds", "600"),
            new("Queues:UnknownMessageMaxAgeSeconds", "300"),
        ]);
        Assert.Throws<OptionsValidationException>(() =>
            invalidUnknownWindow.GetRequiredService<IOptions<QueueOptions>>().Value);

        using var invalidServerTimeout = BuildProvider(
        [
            new("ScheduledJobs:HeartbeatSeconds", "60"),
            new("ScheduledJobs:ServerTimeoutSeconds", "60"),
        ]);
        Assert.Throws<OptionsValidationException>(() =>
            invalidServerTimeout.GetRequiredService<IOptions<ScheduledJobOptions>>().Value);
    }

    [Fact]
    public void Dedicated_queue_must_be_declared_with_add_queued_message_listener_before_startup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:appdb", "Host=127.0.0.1;Port=5432;Database=probe;Username=mt_app;Password=test")])
            .Build();
        var environment = new ProbeHostEnvironment();

        var undeclared = new ServiceCollection();
        undeclared.AddQueues(configuration, environment);
        undeclared.AddSingleton<IQueuedMessageContributor>(new DedicatedQueueContributor("dedicated"));
        using (var undeclaredProvider = undeclared.BuildServiceProvider())
        {
            var failure = Assert.Throws<InvalidOperationException>(() =>
                undeclaredProvider.GetRequiredService<QueuedMessageCatalog>());
            Assert.Contains("dedicated", failure.Message, StringComparison.Ordinal);
        }

        var declared = new ServiceCollection();
        declared.AddQueues(configuration, environment);
        declared.AddQueuedMessageListener("dedicated", maxParallelMessages: 2);
        declared.AddSingleton<IQueuedMessageContributor>(new DedicatedQueueContributor("dedicated"));
        using (var declaredProvider = declared.BuildServiceProvider())
        {
            var catalog = declaredProvider.GetRequiredService<QueuedMessageCatalog>();
            var definition = Assert.Single(catalog.All);
            Assert.Equal("dedicated", definition.Queue);
        }

        var invalidRegistrations = new ServiceCollection();
        Assert.Throws<ArgumentException>(() => invalidRegistrations.AddQueuedMessageListener("Work", 2));
        Assert.Throws<ArgumentException>(() => invalidRegistrations.AddQueuedMessageListener(QueuesRegistration.WorkQueueName, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => invalidRegistrations.AddQueuedMessageListener("dedicated", 0));

        invalidRegistrations.AddQueuedMessageListener("dedicated", 2);
        Assert.Throws<InvalidOperationException>(() => invalidRegistrations.AddQueuedMessageListener("dedicated", 4));
    }

    [Fact]
    public void A_disabled_dedicated_listener_and_its_publisher_share_the_normalized_postgresql_queue()
    {
        const string connection = "Host=127.0.0.1;Port=5432;Database=probe;Username=mt_app;Password=test";
        const string queue = "dedicated-queue";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:appdb", connection)])
            .Build();
        var services = new ServiceCollection();
        services.AddQueues(configuration, new ProbeHostEnvironment());
        services.AddQueuedMessageListener(queue, maxParallelMessages: 1, static _ => false);
        services.AddSingleton<IQueuedMessageContributor>(new DedicatedQueueContributor(queue));
        using var provider = services.BuildServiceProvider();
        var catalog = provider.GetRequiredService<QueuedMessageCatalog>();
        var options = new WolverineOptions();
        options.UsePostgresqlPersistenceAndTransport(connection, QueuesRegistration.SchemaName);

        new QueuedMessageContributorsExtension(catalog, configuration, provider).Configure(options);

        var transport = Assert.Single(options.Transports.OfType<PostgresqlTransport>());
        var endpoint = Assert.Single(transport.Queues);
        Assert.Equal("dedicated_queue", endpoint.Name);
        Assert.Equal(queue, endpoint.EndpointName);
        Assert.False(endpoint.IsListener);
        Assert.Equal("""SELECT EXISTS (SELECT 1 FROM "messaging"."wolverine_queue_dedicated_queue")""",
            QueuedMessageBacklog.WaitingSql(queue));
    }

    private static ServiceProvider BuildProvider(IEnumerable<KeyValuePair<string, string?>> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddApplication();
        return services.BuildServiceProvider();
    }

    private sealed record SampleQueuedMessage(Guid? TenantId) : IQueuedMessage;

    private sealed class MinimalConsumer : IQueuedMessageConsumer<SampleQueuedMessage>
    {
        public Task<Result> ConsumeAsync(SampleQueuedMessage message, CancellationToken ct) =>
            Task.FromResult(Result.Success());
    }

    private sealed class DedicatedQueueContributor(string queue) : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages
        {
            get
            {
                yield return QueuedMessageDefinition.For<SampleQueuedMessage>(
                    "probe.dedicated-work",
                    [TimeSpan.FromSeconds(5)],
                    runsAsPlatform: true,
                    queue: queue);
            }
        }
    }

    private sealed class ProbeHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "ArquitecturaBaseMultitenant.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

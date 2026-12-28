using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>Contrasta lo que ve el operador con pedidos reales y con los pendientes que una cola vacía no revela.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class PlatformStuckWorkTests(ApiFactory factory)
{
    private const string Path = "/api/platform/stuck-work";
    private const string Unknown = "retired.execute";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_installed_queue_function_is_read_once_with_each_of_the_four_area_sources()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = await OperatorAsync(host);
        var installed = host.Services.GetRequiredService<QueuedMessageCatalog>().All
            .Select(message => message.Function).Distinct().Order().ToArray();
        recorder.Take();
        var list = await SummaryAsync(client);
        Assert.Equal(installed, list.Functions.Where(row => row.Key != "other").Select(row => row.Key).Order());
        var expected = 3 + (InstalledModules.IsInstalled("Assistant") ? 1 : 0) + (InstalledModules.IsInstalled("WhatsApp") ? 1 : 0);
        Assert.Equal(expected, recorder.Take().Count(command =>
            command.Sql.Contains("read_stuck_", StringComparison.Ordinal)
            || command.Sql.Contains("\"OutboxMessages\"", StringComparison.Ordinal)
            || command.Sql.Contains("\"AssistantBudgetAlerts\"", StringComparison.Ordinal)));
        Assert.DoesNotContain(list.Functions, row => row.Key is "limits" or "notifications");
        var copy = await TechnicalAsync(client);
        Assert.Contains(copy.Queues, row => row.Queue == "work" && row.Enabled);
        Assert.All(copy.Queues, row => Assert.True(row.Enabled || !row.Listening));
        var files = Function(list, "files");
        Assert.Contains(files.Jobs, job => job.Id == "files.safety-net" && job.Name.Length > 0);
        var detail = await client.GetFromJsonAsync<ScheduledJobDetailResponse>(
            "/api/platform/scheduled-jobs/files.safety-net", Json, Ct);
        Assert.Equal(files.Name, detail!.Work!.Name);
        Assert.All(list.Functions, row =>
        {
            Assert.NotEmpty(row.Measurement);
            Assert.NotEmpty(row.Unit);
            Assert.NotEmpty(row.Meanwhile);
            Assert.NotEmpty(row.NextStep);
        });
    }

    [Fact]
    public async Task A_version_with_a_new_queue_links_it_to_the_existing_schedules_only_on_that_copy()
    {
        await using var app = new ApiFactory { BackgroundJobs = false };
        await app.InitializeAsync();
        await using var newer = app.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IQueuedMessageContributor, ProbeContribution>()));
        using var current = await OperatorAsync(app);
        using var updated = await OperatorAsync(newer);
        Assert.DoesNotContain((await SummaryAsync(current)).Functions, row => row.Key == "limits");
        var added = Function(await SummaryAsync(updated), "limits");
        Assert.Contains(added.Jobs, job => job.Id == "rate-limit.counter-cleanup");
        Assert.Equal(WorkState.UpToDate, added.State);
        Assert.False(added.NeedsAttention);
    }

    [Fact]
    public async Task Without_redis_both_views_remain_available_and_a_delivery_disappears_when_sent()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        await using var isolated = host.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:cache", "127.0.0.1:1"));
        using var client = await OperatorAsync(isolated);
        var checks = isolated.Services.GetRequiredService<HealthCheckService>();
        Assert.Equal(HealthStatus.Degraded, (await checks.CheckHealthAsync(entry => entry.Name == "cache", Ct)).Status);
        var now = isolated.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var waiting = Delivery(now.AddMinutes(-12), now.AddHours(1));
        await using var scope = isolated.Services.CreateAsyncScope();
        await SaveAsync(scope.ServiceProvider, db => db.Add(waiting));
        var jobs = await client.GetFromJsonAsync<ScheduledJobsResponse>("/api/platform/scheduled-jobs", Json, Ct);
        Assert.NotEmpty(jobs!.Jobs);
        var delayed = Function(await SummaryAsync(client), "deliveries");
        Assert.Equal(WorkState.Late, delayed.State);
        Assert.Equal(1, delayed.Items);

        await SaveAsync(scope.ServiceProvider, _ => waiting.MarkSent(now));
        using var recovered = await OperatorAsync(host);
        var delivered = Function(await SummaryAsync(recovered), "deliveries");
        Assert.Equal(0, delivered.Items);
        Assert.Equal(WorkState.UpToDate, delivered.State);
    }

    [Fact]
    public async Task A_rejected_mail_key_is_visible_even_without_failed_dispatch_and_a_rejected_address_is_not()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        using var client = await OperatorAsync(host);
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var waiting = Delivery(now.AddMinutes(-12), now.AddHours(1));
        var rejected = Delivery(now.AddHours(-2), now.AddHours(1));
        var expired = Delivery(now.AddHours(-1), now.AddMinutes(-2));
        var ancient = Delivery(now.AddDays(-3), now.AddDays(-2));
        var scheduled = OutboxMessage.Enqueue(OutboxChannel.Email, "future", now.AddHours(-1),
            discardAfterUtc: now.AddDays(2), notBeforeUtc: now.AddDays(1));
        await using var credentials = new ScriptedSmtpServer(auth: "535 5.7.8 Authentication failed");
        await using var recipient = new ScriptedSmtpServer(recipient: "550 5.1.1 No such user");
        await AttemptAsync(waiting, credentials, now.AddMinutes(-11));
        await AttemptAsync(rejected, recipient, now.AddMinutes(-10));
        Assert.Equal(EmailChannelSender.CredentialsRejectedCode, waiting.LastErrorCode);
        Assert.Equal(EmailChannelSender.RecipientRejectedCode, rejected.LastErrorCode);
        Assert.True(expired.TryExpire(now));
        Assert.True(ancient.TryExpire(now.AddDays(-2)));
        await using var scope = host.Services.CreateAsyncScope();
        await SaveAsync(scope.ServiceProvider, db => db.AddRange(waiting, rejected, expired, ancient, scheduled));
        var deliveries = Function(await SummaryAsync(client), "deliveries");
        Assert.Equal(WorkState.Late, deliveries.State);
        Assert.True(deliveries.NeedsAttention);
        Assert.Equal(2, deliveries.Items);
        Assert.Null(deliveries.Organizations);
        Assert.Null(deliveries.People);
        Assert.NotNull(deliveries.SinceUtc);
        Assert.DoesNotContain((await TechnicalAsync(client)).Messages, row => row.FunctionName == deliveries.Name);

        await SaveAsync(scope.ServiceProvider, _ => waiting.MarkSent(now));
        var one = Function(await SummaryAsync(client), "deliveries");
        Assert.Equal(1, one.Items);
        Assert.NotEqual(deliveries.Unit, one.Unit);
    }

    [Fact]
    public async Task Installed_work_orders_visible_delays_before_hidden_failures_and_keeps_old_and_unknown_requests()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        await using var measured = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IWorkBacklogReader>(new OldAccountBacklog())));
        using var client = await OperatorAsync(measured);
        await using var db = new NpgsqlConnection(host.AdminConnectionString);
        await db.OpenAsync(Ct);
        await using var seed = new NpgsqlCommand("""
            WITH owner AS (
                INSERT INTO dispatch.dispatch_owner (origin, lineage_id)
                VALUES (@origin, gen_random_uuid()) RETURNING origin
            ), pending(contract, age, quantity) AS (
                VALUES ('identity.notify-account-recovery', interval '1 day', 1),
                       ('invitations.check-expiries', interval '2 days', 1),
                       ('retired.execute', interval '40 days', 1),
                       ('identity.notify-account-recovery', interval '40 days', 1),
                       ('retired.execute', interval '1 day', 1001),
                       ('retired.execute', interval '-1 day', 1)
            ), events AS (
                INSERT INTO dispatch.dispatch_events
                    (event_id, origin, effect_key, revision, contract, contract_version, queue, payload, inserted_at, delivery_at)
                SELECT gen_random_uuid(), origin, gen_random_uuid(), 1, contract, 1, 'work', 'sensitive'::bytea,
                       now() - interval '40 days', now() - age
                FROM pending CROSS JOIN owner CROSS JOIN LATERAL generate_series(1, quantity) RETURNING *
            )
            INSERT INTO dispatch.dispatch_effects (origin, effect_key, revision, status, resolved_at)
            SELECT origin, effect_key, revision, 'failed', now() FROM events WHERE contract = 'invitations.check-expiries'
            """, db);
        seed.Parameters.AddWithValue("origin", Guid.NewGuid().ToString("N"));
        await seed.ExecuteNonQueryAsync(Ct);
        var list = await SummaryAsync(client);
        Assert.Equal(2, list.Older); // Un pendiente propio y su mensaje cuentan una vez, más el de la otra función.
        Assert.Equal(3, list.Attention);
        Assert.True(list.FirstPriority < 0);
        Assert.Equal("accounts", list.Functions[0].Key);
        Assert.Equal(WorkState.Late, list.Functions[0].State);
        Assert.Equal(WorkState.Failed, list.Functions[1].State);
        var other = Function(list, "other");
        Assert.Equal(1000, other.Items);
        Assert.True(other.LimitReached);
        Assert.True(Assert.Single(other.Breakdown).LimitReached);
        Assert.DoesNotContain(Unknown, JsonSerializer.Serialize(list, Json));
        // Simular la desconexión después de entregar el código de acceso al operador.
        var health = measured.Services.GetRequiredService<RabbitMqHealthCheck>();
        health.ObservePublisher(null);
        health.Expect(new Dictionary<string, ushort>());
        health.Disconnected("work");
        var copy = await TechnicalAsync(client);
        Assert.Equal(2, copy.Older);
        var message = Assert.Single(copy.Messages, row => row.Contract == Unknown);
        Assert.Equal(1000, message.Items);
        Assert.True(message.LimitReached);
        Assert.Equal(other.Name, message.FunctionName);
        Assert.Equal(other.SinceUtc, message.SinceUtc);
        Assert.DoesNotContain("sensitive", JsonSerializer.Serialize(copy, Json));
        Assert.NotEmpty(copy.Version);
        Assert.True(copy.StartedAtUtc <= copy.ObservedAtUtc);
        Assert.False(copy.PublisherConnected);
        Assert.Contains(copy.Queues, row => row.Queue == "work" && !row.Enabled && !row.Listening);
    }

    private sealed class OldAccountBacklog : IWorkBacklogReader
    {
        public Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct) =>
            Task.FromResult(new WorkBacklogRow("accounts", 0, null, null, null, 1));
    }

    [Fact]
    public async Task A_failed_area_read_never_returns_a_partial_healthy_summary()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        using var client = await OperatorAsync(host);
        await using var db = new NpgsqlConnection(host.AdminConnectionString);
        await db.OpenAsync(Ct);
        await using var deny = new NpgsqlCommand(
            "REVOKE EXECUTE ON FUNCTION tenant.read_stuck_files(timestamptz,timestamptz,int) FROM mt_app", db);
        await deny.ExecuteNonQueryAsync(Ct);
        using var response = await client.GetAsync(Path, Ct);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("read_stuck_files", await response.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData(1000, false)]
    [InlineData(1001, true)]
    public async Task Quantity_limits_apply_only_to_the_value_that_overflowed(int people, bool capped)
    {
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IWorkBacklogReader>();
            services.AddSingleton<IWorkBacklogReader>(new BacklogProbe(people));
        }));
        using var client = await OperatorAsync(host);
        var row = Assert.Single((await SummaryAsync(client)).Functions, item => item.Key == "files");
        Assert.Equal(1, row.Items);
        Assert.False(row.LimitReached);
        Assert.Equal(1000, row.People);
        Assert.Equal(capped, row.PeopleLimitReached);
        Assert.False(row.OrganizationsLimitReached);
    }

    private sealed class BacklogProbe(int people) : IWorkBacklogReader
    {
        public Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct) =>
            Task.FromResult(new WorkBacklogRow("files", 1, 1, people, window.NowUtc, 0));
    }

    private sealed record Probe(Guid? TenantId) : IQueuedMessage;

    private sealed class ProbeContribution : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages { get; } =
        [
            new QueuedMessageDefinition(typeof(Probe), "test.cleanup", [], RequiresKeyRing: false, RunsAsPlatform: true)
            {
                Function = "limits"
            }
        ];
    }

    private static OutboxMessage Delivery(DateTime createdUtc, DateTime discardUtc) =>
        OutboxMessage.Enqueue(OutboxChannel.Email, "private", createdUtc, discardAfterUtc: discardUtc);

    private static async Task AttemptAsync(OutboxMessage message, ScriptedSmtpServer server, DateTime nowUtc)
    {
        using var transport = server.Transport(new EmailHealth());
        var sender = new EmailChannelSender(transport);
        var email = new EmailMessage("recipient@example.test", "Subject", "<b>Body</b>", "Body");
        var receipt = await sender.SendWithReceiptAsync(JsonSerializer.Serialize(email), Ct);
        var lease = Guid.NewGuid();
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, nowUtc, TimeSpan.FromMinutes(1), 3));
        Assert.True(message.TryComplete(lease, receipt.Outcome, null, receipt.SafeCode, nowUtc, TimeSpan.FromSeconds(1), 3));
    }

    private static async Task SaveAsync(IServiceProvider services, Action<ApplicationDbContext> add)
    {
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            add(services.GetRequiredService<ApplicationDbContext>());
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private static WorkFunctionResponse Function(StuckWorkResponse summary, string key) =>
        Assert.Single(summary.Functions, row => row.Key == key);

    private static async Task<StuckWorkResponse> SummaryAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<StuckWorkResponse>(Path, Json, Ct))!;

    private static async Task<TechnicalWorkResponse> TechnicalAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<TechnicalWorkResponse>($"{Path}/technical", Json, Ct))!;

    private static async Task<HttpClient> OperatorAsync(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Jobs.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return client;
    }
}

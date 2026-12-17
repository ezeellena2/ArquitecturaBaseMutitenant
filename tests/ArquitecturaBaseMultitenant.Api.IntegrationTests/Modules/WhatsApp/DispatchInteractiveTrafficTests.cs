using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    // La variante larga se ejecuta a pedido. El mismo recorrido corto protege la prioridad en CI.
    [Theory]
    [InlineData(120)]
    [InlineData(1000, Explicit = true)]
    public Task Interactive_messages_finish_while_a_broadcast_is_still_sending(int audience) =>
        RunTrafficAsync(audience, grouped: false);

    [Fact(Explicit = true)]
    public Task Two_replicas_share_wakeups_during_a_broadcast_with_interactive_traffic() =>
        RunTrafficAsync(1000, grouped: true);

    [Fact(Explicit = true)]
    public Task Trace_assistant_turns_during_and_after_a_broadcast() =>
        RunTrafficAsync(1000, grouped: true, profile: true);

    [Fact(Explicit = true)]
    public Task Trace_assistant_turns_without_broadcast() =>
        RunTrafficAsync(0, grouped: true, profile: true);

    private static async Task RunTrafficAsync(int audience, bool grouped, bool profile = false)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(grouped ? 16 : 6));
        var ct = limit.Token;
        using var timings = profile ? new AssistantTrafficTimings() : null;
        string[] queues = ["outbox", "whatsappinbound", "assistant", "whatsapp"];
        await using var session = await AssistantTurnTestSession.CreateAsync(access: "business", workerEnabled: false,
            configure: builder => timings?.Configure(builder, "api", traceHttp: audience == 0), ownServer: true, statementStatistics: profile && audience == 0,
            prepareDatabase: async instance =>
            {
                // El registro de la cuenta ya deja una señal de salida, incluso en la copia sin consumidores.
                await using var database = NpgsqlDataSource.Create(instance.AdminConnectionString);
                await InstallOriginAsync(database, ct);
                await ActivateRoutesAsync(database, queues, ct);
            });
        var app = session.Factory;
        var conversation = await session.ConversationAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        var (publisher, receiver) = await CreateRolesAsync(app, ct);
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        await using var broker = BuildBroker(password);
        var factory = await StartBrokerAsync(broker, password, ct);
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        await DeclareQueuesAsync(channel, queues, ct);

        var phone = "interactive-" + Guid.NewGuid().ToString("N")[..12];
        var http = new BroadcastTraffic(audience);
        var first = new SharedLeaseProbe();
        var second = new SharedLeaseProbe();
        if (grouped) await SharedLeaseProbe.InstallAsync(admin, ct);
        void Configure(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder, SharedLeaseProbe probe)
        {
            timings?.Configure(builder, probe == first ? "worker-1" : "worker-2");
            builder.UseSetting("WhatsApp:PhoneNumberId", phone);
            builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
            builder.UseSetting("WhatsApp:AppSecret", WhatsAppInboundDrainTests.Secret);
            builder.UseSetting("WhatsApp:VerifyToken", "fixture-verify");
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", "true");
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.UseSetting("FileDispatch:Enabled", "true");
            builder.UseSetting("FileDispatch:Origin", "local");
            builder.UseSetting("FileDispatch:AdditionalQueues", string.Join(',', queues));
            builder.UseSetting("ConnectionStrings:file-broker", $"amqp://files:{password}@{factory.HostName}:{factory.Port}");
            builder.UseSetting("ConnectionStrings:file-publisher", publisher);
            builder.UseSetting("ConnectionStrings:file-receiver", receiver);
            builder.ConfigureTestServices(services =>
            {
                ApiFactory.RemoveHostedServices(services);
                services.AddHostedService<FileDispatchHost>();
                if (grouped) probe.Register(services);
                services.RemoveAll<IWhatsAppInboundConsumer>();
                services.AddScoped<IWhatsAppInboundConsumer, InteractiveReply>();
                services.Replace(ServiceDescriptor.Singleton<IWhatsAppTemplateClient>(new WhatsAppBroadcastPacingTests.UnlimitedTemplateClient()));
                services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => http);
            });
        }
        await using var consumer = session.Replica(builder => Configure(builder, first));
        await using var other = grouped ? session.Replica(builder => Configure(builder, second)) : null;
        using var client = consumer.CreateClient();
        using var otherClient = other?.CreateClient();
        var timer = Stopwatch.StartNew();
        var start = 0L;
        if (audience == 0 && timings is not null)
        {
            await using var statements = new AssistantStatementWindow(app);
            await statements.InstallAsync(ct);
            await statements.ResetAsync(ct);
            await Task.Delay(TimeSpan.FromSeconds(12), ct);
            await statements.ReportAsync("inicio-12s", false, ct);
            for (int n = 1; n <= 4; n++)
            {
                if (n > 1) conversation = await session.ConversationAsync();
                var label = n == 1 ? "pausa-12s" : $"rapida-{n - 1}";
                var titles = session.Provider.TitleCalls;
                await statements.ResetAsync(ct);
                await SendTurnAsync(label, pause: n == 1);
                // El cliente ya recibió done. También debe haber terminado el trabajo en RabbitMQ.
                await WaitForAsync(statements.Control, $"""
                    SELECT count(*)={n} FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f
                    USING(origin,effect_key,revision) WHERE e.queue='assistant' AND e.delivery_at IS NULL
                    AND e.published_at IS NOT NULL AND f.status='done'
                    """, null, ct);
                await statements.ReportAsync(label, true, ct);
                timings.Mark($"títulos={session.Provider.TitleCalls - titles}");
                Assert.Equal(n, session.Provider.Calls);
            }
            await ReportTurnsAsync(timings, 4);
            await statements.ResetAsync(ct);
            await Task.Delay(TimeSpan.FromSeconds(12), ct);
            await statements.ReportAsync("reposo-12s", false, ct);
            return;
        }
        var (tenant, _) = await WhatsAppBroadcastPacingTests.SeedBroadcastScenarioAsync(app, true, audience, 0,
            TimeProvider.System.GetUtcNow().UtcDateTime);
        Assert.NotEqual(session.TenantId, tenant);
        timer.Restart();
        if (!profile)
        {
            var (expired, _) = await WhatsAppBroadcastPacingTests.SeedBroadcastScenarioAsync(app, true, 1, 0,
                TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(-2));
            await TriggerAsync(consumer.Services, expired, ct);
            await WaitForAsync(admin, $"""
                SELECT count(*)=2 FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f
                USING(origin,effect_key,revision) WHERE e.tenant_id='{expired}' AND e.contract='whatsapp.trigger-broadcast'
                AND f.status='done'
                """, null, ct);
            await using var check = consumer.Services.CreateAsyncScope();
            using var access = check.ServiceProvider.GetRequiredService<ITenantScope>().Enter(expired);
            var context = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var campaign = await context.Set<WhatsAppBroadcast>().AsNoTracking().SingleAsync(ct);
            Assert.Equal(WhatsAppBroadcastPauseReason.WindowExpired, campaign.PausedReason);
            Assert.Empty(http.Sent);
            await using var notices = admin.CreateCommand("SELECT count(*) FROM platform.\"OutboxMessages\" WHERE \"TenantId\"=$1 AND \"Channel\"='whatsapp'");
            notices.Parameters.AddWithValue(expired);
            Assert.Equal(0L, await notices.ExecuteScalarAsync(ct));
        }
        await TriggerAsync(consumer.Services, tenant, ct);
        await http.Started.Task.WaitAsync(TimeSpan.FromSeconds(45), ct);
        start = timer.ElapsedMilliseconds;
        session.Provider.Release();
        var assistant = SendTurnAsync("primero");
        await Task.WhenAll(Enumerable.Range(0, 3).Select(async i =>
        {
            using var result = await WhatsAppInboundDrainTests.PostSignedWebhookAsync(i == 1 ? otherClient ?? client : client, phone, $"+549114000000{i + 1}",
                "wamid.interactive." + Guid.NewGuid().ToString("N"), "Consulta");
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        }));
        await http.Replied.Task.WaitAsync(TimeSpan.FromSeconds(60), ct);
        var repliesMs = timer.ElapsedMilliseconds - start;
        var whenReplied = http.Sent.Count;
        var (assistantMs, whenAnswered) = await assistant;
        Assert.Equal(1, session.Provider.Calls);
        // El título opcional usa el mismo proveedor que la respuesta del turno.
        Assert.InRange(session.Provider.TitleCalls, 0, 1);
        Assert.NotEmpty(session.Provider.Invocations);
        Assert.All(session.Provider.Invocations, call =>
        {
            Assert.Equal(session.TenantId, call.TenantId);
            Assert.Equal(session.Account.UserId, call.Owner);
            Assert.False(call.HasTransaction);
            Assert.False(call.HasHttpRequest);
        });
        Assert.InRange(whenReplied, 1, audience - 1);
        Assert.InRange(whenAnswered, 1, audience - 1);
        if (profile)
        {
            for (int n = 1; n <= 2; n++)
            {
                conversation = await session.ConversationAsync();
                var (_, sent) = await SendTurnAsync($"durante-{n}");
                Assert.InRange(sent, 1, audience - 1);
            }
        }
        await http.Completed.Task.WaitAsync(ct);
        await WaitForAsync(admin, $"""
            SELECT count(*)={audience} FROM platform."OutboxMessages" m
            JOIN tenant."WhatsAppBroadcastRecipients" r ON m."Id"=r."OutboxMessageId" AND m."TenantId"=r."TenantId"
            WHERE m."TenantId"='{tenant}' AND m."Channel"='whatsapp' AND m."Status"='Sent' AND r."Status"='Sent'
            """, null, ct);
        await WaitForAsync(admin, """
            SELECT count(DISTINCT e.queue)=4 FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f
            USING(origin,effect_key,revision) WHERE e.queue IN ('outbox','whatsappinbound','assistant','whatsapp')
            AND f.status='done' AND e.published_at IS NOT NULL
            """, null, ct);
        Assert.Equal(audience, http.Sent.Count);
        Assert.Equal(audience, http.Sent.Distinct().Count());
        Assert.Equal(3, http.Replies.Count);
        Assert.Equal(3, http.Replies.Distinct().Count());
        if (!profile) await VerifyBusinessEffectsAsync(admin, tenant, session, conversation.Id, audience, ct);
        foreach (var queue in queues) Assert.Equal(0u, await channel.MessageCountAsync("failed." + queue, ct));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Audience={audience}, total={timer.ElapsedMilliseconds} ms, replies={repliesMs} ms at {whenReplied}, assistant={assistantMs} ms at {whenAnswered}");
        if (timings is not null)
        {
            await WaitForAsync(admin, """
                SELECT NOT EXISTS (SELECT FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f
                    USING(origin,effect_key,revision) WHERE e.queue='outbox' AND e.delivery_at IS NULL
                    AND f.status IS DISTINCT FROM 'done')
                """, null, ct);
            for (int n = 1; n <= 2; n++)
            {
                conversation = await session.ConversationAsync();
                await SendTurnAsync($"después-{n}");
            }
            await ReportTurnsAsync(timings, 5);
        }
        else if (grouped)
        {
            await WaitForAsync(admin, $"""
                SELECT count(*)={audience + 3} FROM platform."OutboxMessages"
                WHERE "Channel"='whatsapp' AND "Status"='Sent' AND "Attempts"=1
                """, null, ct);
            await using var count = admin.CreateCommand("""
                SELECT count(*)::int FROM dispatch.dispatch_events WHERE queue='outbox' AND delivery_at IS NOT NULL
                """);
            var alarms = Assert.IsType<int>(await count.ExecuteScalarAsync(ct));
            var claims = first.Claims.Concat(second.Claims).ToArray();
            var deferred = first.Deferred.Concat(second.Deferred).ToArray();
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"Reservas por copia={first.Claims.Count}/{second.Claims.Count}, avisos diferidos={alarms}, postergaciones={deferred.Length}");
            Assert.NotEmpty(first.Claims);
            Assert.NotEmpty(second.Claims);
            Assert.Equal(audience + 3, claims.Distinct().Count());
            Assert.Equal(deferred.Order(), claims.GroupBy(id => id).SelectMany(g => g.Skip(1)).Order());
            Assert.InRange(alarms, 1, audience);
            await using var remaining = admin.CreateCommand("""
                SELECT greatest(interval '0', max(delivery_at)-clock_timestamp())
                FROM dispatch.dispatch_events WHERE queue='outbox'
                """);
            await Task.Delay(Assert.IsType<TimeSpan>(await remaining.ExecuteScalarAsync(ct)), ct);
            await WaitForAsync(admin, """
                SELECT NOT EXISTS (SELECT FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f
                    USING(origin,effect_key,revision) WHERE e.queue='outbox'
                    AND (e.published_at IS NULL OR f.status IS DISTINCT FROM 'done'))
                """, null, ct);
            Assert.Equal(alarms, await count.ExecuteScalarAsync(ct));
            Assert.Equal(audience, http.Sent.Count);
            Assert.Equal(3, http.Replies.Count);
            Assert.Equal(1, session.Provider.Calls);
            foreach (var queue in queues) Assert.Equal(0u, await channel.MessageCountAsync("failed." + queue, ct));
        }

        async Task ReportTurnsAsync(AssistantTrafficTimings observations, int expected)
        {
            observations.Report();
            Assert.Equal(expected, session.Provider.Calls);
            await WaitForAsync(admin, $"""
                SELECT count(*)={expected} FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f
                USING(origin,effect_key,revision) WHERE e.queue='assistant' AND e.delivery_at IS NULL
                AND e.published_at IS NOT NULL AND f.status='done'
                """, null, ct);
            await using var events = admin.CreateCommand("""
                SELECT extract(epoch FROM published_at-inserted_at)*1000,extract(epoch FROM resolved_at-inserted_at)*1000
                FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
                WHERE e.queue='assistant' AND e.delivery_at IS NULL ORDER BY inserted_at
                """);
            await using var rows = await events.ExecuteReaderAsync(ct);
            var count = 0;
            while (await rows.ReadAsync(ct))
                TestContext.Current.TestOutputHelper?.WriteLine($"turno={++count} publicado_ms={rows[0]} cerrado_ms={rows[1]}");
            Assert.Equal(expected, count);
        }

        async Task<(long, int)> SendTurnAsync(string scenario, bool pause = false)
        {
            timings?.Start(scenario, complete: audience == 0);
            using var request = AssistantTurnTestSession.Request(HttpMethod.Post,
                session.Path + $"/conversations/{conversation.Id:D}/messages",
                AssistantTurnTestSession.Body(conversation, "Consulta durante la difusión"), Guid.NewGuid());
            using var response = await session.OpenStreamAsync(request, ct);
            timings?.Mark("cabeceras");
            using var stream = await AssistantSseTestReader.OpenAsync(response, ct);
            var textReceived = false;
            while (true)
            {
                var frame = await stream.NextAsync(ct);
                Assert.NotEqual("error", frame.Event);
                if (frame.Event == "delta" && !textReceived)
                {
                    textReceived = true;
                    timings?.Mark("primer texto");
                    if (pause)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(12), ct);
                        session.Provider.Release();
                    }
                }
                if (frame.Event == "done") break;
            }
            timings?.Finish(http.Sent.Count);
            if (audience == 0) timings?.CheckCoverage();
            Assert.True(textReceived);
            return (timer.ElapsedMilliseconds - start, http.Sent.Count);
        }
    }

    private static async Task VerifyBusinessEffectsAsync(NpgsqlDataSource admin, Guid campaignTenant, AssistantTurnTestSession session,
        Guid conversationId, int audience, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(40));
        await WaitForAsync(admin, $"""
            SELECT count(*)={audience + 3}
               AND count(DISTINCT m."ProviderMessageId")={audience + 3}
               AND count(*) FILTER (WHERE m."TenantId"='{campaignTenant}')={audience}
            FROM platform."OutboxMessages" m
            JOIN identity."WhatsAppMessages" a ON a."OutboxMessageId"=m."Id"
              AND a."Wamid"=m."ProviderMessageId" AND a."EventType"='accepted'
            WHERE m."Channel"='whatsapp' AND m."Status"='Sent' AND m."Attempts"=1 AND m."LeaseId" IS NULL
            """, null, limit.Token);
        var history = await session.HistoryAsync(conversationId, limit.Token);
        Assert.NotNull(history);
        Assert.Null(history.ActiveTurnId);
        var answer = Assert.Single(history.Messages.Items, message => message.Role == AssistantMessageRole.Assistant);
        Assert.Equal(AssistantMessageStatus.Complete, answer.Status);
        Assert.Equal(AssistantTurnTestProvider.Answer, answer.Text);
    }

    // El bot se sustituye por una respuesta determinista. El webhook, las dos colas y la aceptación son reales.
    private sealed class InteractiveReply(IServiceScopeFactory scopes, TimeProvider clock) : IWhatsAppInboundConsumer
    {
        public async Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct)
        {
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            var until = clock.GetUtcNow().UtcDateTime.AddMinutes(10);
            var reply = new WhatsAppOutboundMessage(context.Message.PhoneNumberId, context.Contact!.WaId,
                string.Empty, string.Empty, [], Body: "Respuesta", ReplyExpiresAtUtc: until);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<IOutbox>().Enqueue("whatsapp", JsonSerializer.Serialize(reply),
                    options: reply.QueueOptions(OutboxPriority.Reply, until));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(saved.IsSuccess);
        }
    }

    private static async Task TriggerAsync(IServiceProvider root, Guid tenant, CancellationToken ct)
    {
        await using var turn = root.CreateAsyncScope();
        var services = turn.ServiceProvider;
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var broadcast = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcast>().AsNoTracking().SingleAsync(ct);
        var issuer = services.GetRequiredService<WhatsAppBroadcastTriggerIssuer>();
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await issuer.ScheduleAsync(broadcast, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(result.IsSuccess);
    }

    private sealed class BroadcastTraffic(int audience) : HttpMessageHandler
    {
        public ConcurrentQueue<string> Sent { get; } = new();
        public ConcurrentQueue<string> Replies { get; } = new();
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Replied { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            var root = body.RootElement;
            var destination = root.GetProperty("to").GetString()!;
            if (root.TryGetProperty("template", out _))
            {
                Sent.Enqueue(destination);
                Started.TrySetResult();
                if (Sent.Count >= audience) Completed.TrySetResult();
            }
            else
            {
                Replies.Enqueue(destination);
                if (Replies.Count >= 3) Replied.TrySetResult();
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { messages = new[] { new { id = "wamid.traffic." + Guid.NewGuid().ToString("N") } } }),
            };
        }
    }
}

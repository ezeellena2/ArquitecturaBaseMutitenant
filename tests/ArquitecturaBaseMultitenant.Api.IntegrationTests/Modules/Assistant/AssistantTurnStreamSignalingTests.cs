using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StackExchange.Redis;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// ADR 0077 §1 y ADR 0058 (KAN-455): el stream SSE y el monitor de un turno activo despiertan por señal entre copias
/// (<c>mt:assistant:turn:{turnId}</c>, payload fijo <c>"u"</c>/<c>"s"</c> sin PII) sin sondear PostgreSQL a 100/200 ms ni
/// inundar <c>OperationLog</c> con eventos <c>Information</c>, y usan el latido HTTP cuando Redis no está.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantTurnStreamSignalingTests
{
    private const string DeadRedis = "127.0.0.1:1";
    private static readonly TimeSpan SignalWakeup = TimeSpan.FromSeconds(3);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cross_replica_turn_stream_wakes_via_Redis_without_idle_SQL_polling_PII_or_info_logs()
    {
        var sqlObserver = new TurnReadSqlCounter();
        await using var session = await AssistantTurnTestSession.CreateAsync(
            access: "business",
            workerEnabled: false,
            databaseObserver: sqlObserver,
            configure: builder => builder.ConfigureServices(services => services.PostConfigure<AssistantOptions>(options => options.StreamHeartbeatInterval = TimeSpan.FromSeconds(1))));
        await using var workerReplica = session.Replica();
        using var _ = workerReplica.CreateClient();

        using var redis = await ConnectionMultiplexer.ConnectAsync(await SharedRedis.ConnectionStringAsync());
        var redisPayloads = new ConcurrentQueue<(string Channel, string Payload)>();
        var patternQueue = await redis.GetSubscriber().SubscribeAsync(RedisChannel.Pattern("mt:assistant:turn:*"));
        patternQueue.OnMessage(message => redisPayloads.Enqueue((message.Channel.ToString(), message.Message.ToString())));

        try
        {
            var conversation = await session.ConversationAsync();
            const string SecretPrompt = "Consulta confidencial KAN-455 que nunca viaja por Redis";
            using var send = AssistantTurnTestSession.Request(
                HttpMethod.Post,
                session.Path + $"/conversations/{conversation.Id:D}/messages",
                AssistantTurnTestSession.Body(conversation, SecretPrompt),
                Guid.NewGuid());

            using var response = await session.OpenStreamAsync(send, Ct);
            using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);

            var start = await stream.NextAsync(Ct);
            Assert.Equal("start", start.Event);
            var turnId = start.Data.GetProperty("turnId").GetGuid();

            var firstDelta = await stream.NextAsync(Ct);
            Assert.Equal("delta", firstDelta.Event);
            Assert.Equal(AssistantTurnTestProvider.Prefix, firstDelta.Data.GetProperty("text").GetString());

            // El proveedor conserva el primer texto. Ya llegaron los avisos iniciales. En esta ventana vencen
            // varios latidos HTTP y los dos antiguos plazos de 2 s, pero todavía no corresponde renovar la reserva.
            await Task.Delay(500, Ct);
            var sqlBeforeIdle = sqlObserver.TurnReadQueries;
            await Task.Delay(4_500, Ct);
            var idleTurnReads = sqlObserver.TurnReadQueries - sqlBeforeIdle;
            TestContext.Current.TestOutputHelper?.WriteLine($"Lecturas de AssistantTurns en 4,5 s sin novedades (ambas copias) = {idleTurnReads}");
            Assert.Equal(0, idleTurnReads);

            var wakeupWatch = Stopwatch.StartNew();
            session.Provider.Release();
            var nextFrame = await stream.NextAsync(Ct);
            wakeupWatch.Stop();

            Assert.True(
                wakeupWatch.Elapsed < SignalWakeup,
                $"Expected cross-replica signal wakeup under {SignalWakeup.TotalMilliseconds:F0} ms, actual: {wakeupWatch.Elapsed.TotalMilliseconds:F1} ms (frame: {nextFrame.Event}).");

            var terminal = nextFrame.Event is "done" or "error" ? nextFrame : await stream.TerminalAsync(Ct);
            Assert.Equal("done", terminal.Event);

            var expectedChannel = $"mt:assistant:turn:{turnId:D}";
            var turnMessages = redisPayloads.Where(item => item.Channel == expectedChannel).Select(item => item.Payload).ToArray();
            Assert.NotEmpty(turnMessages);
            Assert.All(turnMessages, payload => Assert.Equal("u", payload));
            Assert.DoesNotContain(redisPayloads, item =>
                item.Payload.Contains(SecretPrompt, StringComparison.Ordinal)
                || item.Payload.Contains(AssistantTurnTestProvider.Prefix.Trim(), StringComparison.Ordinal));

            var logs = session.Provider.Logs.Snapshot();
            Assert.DoesNotContain(logs, line =>
                line.EndsWith("Handling AssistantTurnRead", StringComparison.Ordinal)
                || line.Contains("Handled AssistantTurnRead ", StringComparison.Ordinal)
                || line.EndsWith("Handling AssistantTurnCheck", StringComparison.Ordinal)
                || line.Contains("Handled AssistantTurnCheck ", StringComparison.Ordinal));
        }
        finally
        {
            await patternQueue.UnsubscribeAsync();
        }
    }

    [Fact]
    public async Task Cross_replica_stop_publishes_fixed_signal_and_aborts_turn_before_lease_renewal()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync(
            access: "consumer",
            workerEnabled: false);
        await using var workerReplica = session.Replica();
        using var _ = workerReplica.CreateClient();

        using var redis = await ConnectionMultiplexer.ConnectAsync(await SharedRedis.ConnectionStringAsync());
        var stopSignals = new ConcurrentQueue<string>();

        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(
            HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, "Turno a detener por señal"),
            Guid.NewGuid());

        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);

        var start = await stream.NextAsync(Ct);
        Assert.Equal("start", start.Event);
        var turnId = start.Data.GetProperty("turnId").GetGuid();

        var channelQueue = await redis.GetSubscriber().SubscribeAsync(RedisChannel.Literal($"mt:assistant:turn:{turnId:D}"));
        channelQueue.OnMessage(message => stopSignals.Enqueue(message.Message.ToString()));

        try
        {
            var firstDelta = await stream.NextAsync(Ct);
            Assert.Equal("delta", firstDelta.Event);

            // El monitor de la otra copia espera Detener o la renovación de su reserva.
            await Task.Delay(300, Ct);

            using var stopRequest = AssistantTurnTestSession.Request(
                HttpMethod.Post,
                session.Path + $"/conversations/{conversation.Id:D}/turns/{turnId:D}/stop",
                "{}",
                Guid.NewGuid());
            using var stopResponse = await session.Client.SendAsync(stopRequest, Ct);
            Assert.Equal(HttpStatusCode.NoContent, stopResponse.StatusCode);

            var stopWatch = Stopwatch.StartNew();
            var terminal = await stream.TerminalAsync(Ct);
            stopWatch.Stop();

            Assert.Equal("done", terminal.Event);
            Assert.Equal("Stopped", terminal.Data.GetProperty("message").GetProperty("status").GetString());
            Assert.Contains("s", stopSignals);
            Assert.True(
                stopWatch.Elapsed < SignalWakeup,
                $"Expected cross-replica stop + terminal delivery under {SignalWakeup.TotalMilliseconds:F0} ms, actual: {stopWatch.Elapsed.TotalMilliseconds:F1} ms.");
        }
        finally
        {
            await channelQueue.UnsubscribeAsync();
        }
    }

    [Fact]
    public async Task Without_Redis_turn_stream_uses_the_HTTP_heartbeat_and_completes_cleanly()
    {
        static void ConfigureDeadRedis(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            builder.ConfigureServices(services => services.PostConfigure<AssistantOptions>(options => options.StreamHeartbeatInterval = TimeSpan.FromSeconds(3)));
            builder.UseSetting("ConnectionStrings:cache", DeadRedis);
            builder.UseSetting("Cache:ConnectTimeoutMilliseconds", "100");
            builder.UseSetting("Cache:OperationTimeoutMilliseconds", "50");
        }

        await using var session = await AssistantTurnTestSession.CreateAsync(
            access: "consumer",
            workerEnabled: false,
            configure: ConfigureDeadRedis);
        await using var workerReplica = session.Factory.WithWebHostBuilder(builder =>
        {
            ConfigureDeadRedis(builder);
            builder.UseSetting("Assistant:Platform:ApiKey", "isolated-turn-provider-key");
            builder.UseSetting("Assistant:TurnWorkerEnabled", "true");
            builder.ConfigureTestServices(services =>
            {
                Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions
                    .RemoveAll<ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations.IChatClientFactory>(services);
                Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions
                    .AddScoped(services, session.Provider.Factory);
            });
        });
        using var _ = workerReplica.CreateClient();

        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(
            HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, "Turno sin Redis"),
            Guid.NewGuid());

        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);

        Assert.Equal("start", (await stream.NextAsync(Ct)).Event);
        var firstDelta = await stream.NextAsync(Ct);
        Assert.Equal("delta", firstDelta.Event);

        // Sin Redis, el pulso HTTP permite observar el cierre en la otra copia.
        await Task.Delay(200, Ct);
        var fallbackWatch = Stopwatch.StartNew();
        session.Provider.Release();
        var terminal = await stream.TerminalAsync(Ct);
        fallbackWatch.Stop();

        Assert.Equal("done", terminal.Event);
        Assert.InRange(fallbackWatch.Elapsed, TimeSpan.FromMilliseconds(2_100), TimeSpan.FromSeconds(10));

        var history = await session.HistoryAsync(conversation.Id, Ct);
        Assert.NotNull(history);
        Assert.Contains(history.Messages.Items, message => message.Text == AssistantTurnTestProvider.Answer);
    }

    private sealed class TurnReadSqlCounter : DbCommandInterceptor
    {
        private int _turnReadQueries;

        public int TurnReadQueries => Volatile.Read(ref _turnReadQueries);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("\"AssistantTurns\"", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _turnReadQueries);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}

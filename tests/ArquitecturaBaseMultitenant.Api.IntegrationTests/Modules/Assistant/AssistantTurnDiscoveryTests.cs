using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-120: descubrimiento coordinado entre copias con <c>FOR UPDATE SKIP LOCKED</c> sobre PostgreSQL real y flujo
/// completo de reintento acotado ante HTTP 429 únicamente antes de emitir texto.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantTurnDiscoveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rescue_prioritizes_a_missing_signal_over_a_full_batch_waiting_for_capacity()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var now = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var missing = Guid.NewGuid();
        var firstTenant = Guid.NewGuid();
        await using var producer = factory.WithWebHostBuilder(builder => builder.UseSetting("Assistant:TurnWorkerEnabled", "false"));
        using var scope = producer.Services.CreateScope();
        var services = scope.ServiceProvider;
        const ArquitecturaBaseMultitenant.Domain.Tenancy.TenantKind kind = ArquitecturaBaseMultitenant.Domain.Tenancy.TenantKind.Business;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            for (var index = 0; index < 250; index++)
            {
                var work = AssistantTurnWork.Create(Guid.NewGuid(), Guid.NewGuid(), Access.Business, firstTenant, kind, "es-AR",
                    "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "fixture-model", "Low",
                    AssistantKeyFunding.PlatformKey, now.AddMinutes(-3), now.AddMinutes(1));
                work.Wait(now.AddMinutes(-2));
                db.Add(work);
            }
            db.Add(AssistantTurnWork.Create(missing, Guid.NewGuid(), Access.Business, Guid.NewGuid(), kind, "es-AR",
                "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "fixture-model", "Low",
                AssistantKeyFunding.OwnKey, now.AddMinutes(-2), now.AddMinutes(1)));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        var repo = services.GetRequiredService<IAssistantTurnRepository>();
        var batch = await repo.ListRescuableAsync(now, now.AddMinutes(-1), null, 250, Ct);
        Assert.Equal(250, batch.Count);
        Assert.Equal(missing, batch[0].Id);
        Assert.Equal(250, batch.Distinct().Count());

        var rescue = ActivatorUtilities.CreateInstance<ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.AssistantTurnSafetyNetParticipant>(services);
        await rescue.RunAsync(now, Ct);
        Assert.Empty(await repo.ListRescuableAsync(now, now, null, 250, Ct));
    }

    [Fact]
    public async Task Two_simultaneous_reservations_with_for_update_skip_locked_allow_only_one_winner_and_expired_lease_reopens()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var turnId = Guid.NewGuid();
        using (var seedScope = factory.Services.CreateScope())
        {
            var services = seedScope.ServiceProvider;
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.Add(AssistantTurnWork.Create(turnId, Guid.NewGuid(), Access.Platform, null, null, "es-AR",
                    "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "fixture-model", "Low",
                    AssistantKeyFunding.PlatformKey, nowUtc.AddMinutes(-2), nowUtc.AddHours(1)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess, saved.Error.Code);
        }

        // First transaction locks the row before committing; a concurrent second reservation skips it instead of blocking.
        var firstReserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        AssistantTurnDiscovery? secondAttempt = null;

        var firstTask = Task.Run(async () =>
        {
            using var scope1 = factory.Services.CreateScope();
            var uow1 = scope1.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var repo1 = scope1.ServiceProvider.GetRequiredService<IAssistantTurnRepository>();
            var res = await uow1.ExecuteInTransactionAsync(async ct =>
            {
                var row = await repo1.LockReadyAsync(turnId, nowUtc, ct);
                var lease = Guid.NewGuid();
                var claimed = row is not null && row.Claim(lease, nowUtc, TimeSpan.FromSeconds(45)) ? (TurnId: row.Id, LeaseId: lease) : default((Guid TurnId, Guid LeaseId)?);
                firstReserved.TrySetResult();
                await releaseFirst.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
                return Result.Success(claimed);
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(res.IsSuccess, res.Error.Code);
            return res.Value;
        }, Ct);

        await firstReserved.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        try
        {
            using var scope2 = factory.Services.CreateScope();
            var service2 = scope2.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>();
            var res2 = await service2.ReserveAsync(turnId, Ct);
            Assert.True(res2.IsSuccess, res2.Error.Code);
            secondAttempt = res2.Value;
        }
        finally
        {
            releaseFirst.TrySetResult();
        }

        var firstWinner = await firstTask;

        Assert.NotNull(firstWinner);
        Assert.Equal(turnId, firstWinner.Value.TurnId);
        Assert.Null(secondAttempt);

        // While the lease is active, a third pass takes nothing.
        using (var scope3 = factory.Services.CreateScope())
        {
            var service3 = scope3.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>();
            var empty = await service3.ReserveAsync(turnId, Ct);
            Assert.True(empty.IsSuccess, empty.Error.Code);
            Assert.Null(empty.Value);
        }

        // Foreign lease cannot reclaim a reserved turn, whereas an expired lease reopens for a new pass.
        var originalLease = firstWinner.Value.LeaseId;
        using (var checkScope = factory.Services.CreateScope())
        {
            var services = checkScope.ServiceProvider;
            var check = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var row = await db.Set<AssistantTurnWork>().SingleAsync(item => item.Id == turnId, ct);
                Assert.Equal(AssistantTurnStatus.Running, row.Status);
                Assert.Equal(originalLease, row.LeaseId);
                Assert.False(row.Claim(Guid.NewGuid(), nowUtc, TimeSpan.FromSeconds(45)));
                Assert.True(row.Claim(originalLease, nowUtc, TimeSpan.FromSeconds(45)));
                db.Entry(row).Property(item => item.LeaseExpiresAtUtc).CurrentValue = nowUtc.AddSeconds(-1);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(check.IsSuccess, check.Error.Code);
        }

        using (var recoverScope = factory.Services.CreateScope())
        {
            var service4 = recoverScope.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>();
            var reopened = await service4.ReserveAsync(turnId, Ct);
            Assert.True(reopened.IsSuccess, reopened.Error.Code);
            Assert.NotNull(reopened.Value);
            Assert.Equal(turnId, reopened.Value.TurnId);
            Assert.NotNull(reopened.Value.LeaseId);
            Assert.NotEqual(originalLease, reopened.Value.LeaseId);
        }
    }

    /// <summary>
    /// 0064 §6 en el SQL de la reserva por id: un turno que selló un motor más nuevo espera a la copia que lo conoce
    /// mientras esté en plazo; vencido, esta copia lo reserva para cerrarlo.
    /// </summary>
    [Fact]
    public async Task A_turn_sealed_by_a_newer_engine_is_not_reserved_while_its_deadline_has_not_passed()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var (newer, expiredNewer, known) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        using (var seedScope = factory.Services.CreateScope())
        {
            var services = seedScope.ServiceProvider;
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                foreach (var (id, createdAtUtc, deadlineAtUtc, engine) in new[]
                {
                    (newer, nowUtc.AddMinutes(-10), nowUtc.AddHours(1), AssistantTurnWork.CurrentEngineVersion + 1),
                    (expiredNewer, nowUtc.AddMinutes(-9), nowUtc.AddMinutes(-1), AssistantTurnWork.CurrentEngineVersion + 1),
                    (known, nowUtc.AddMinutes(-8), nowUtc.AddHours(1), AssistantTurnWork.CurrentEngineVersion),
                })
                {
                    var work = AssistantTurnWork.Create(id, Guid.NewGuid(), Access.Platform, null, null, "es-AR",
                        "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "fixture-model", "Low",
                        AssistantKeyFunding.PlatformKey, createdAtUtc, deadlineAtUtc);
                    db.Add(work);
                    db.Entry(work).Property(row => row.EngineVersion).CurrentValue = engine;
                }
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess, saved.Error.Code);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var discovery = scope.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>();
            var newerReserved = await discovery.ReserveAsync(newer, Ct);
            var expiredReserved = await discovery.ReserveAsync(expiredNewer, Ct);
            var knownReserved = await discovery.ReserveAsync(known, Ct);

            Assert.True(newerReserved.IsSuccess, newerReserved.Error.Code);
            Assert.Null(newerReserved.Value);
            Assert.True(expiredReserved.IsSuccess, expiredReserved.Error.Code);
            Assert.Equal((expiredNewer, false), (expiredReserved.Value!.TurnId, expiredReserved.Value.KnownEngine));
            Assert.True(knownReserved.IsSuccess, knownReserved.Error.Code);
            Assert.Equal((known, true), (knownReserved.Value!.TurnId, knownReserved.Value.KnownEngine));
        }

        using var readScope = factory.Services.CreateScope();
        var waiting = await readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantTurnWork>().AsNoTracking()
            .SingleAsync(row => row.Id == newer, Ct);
        Assert.Equal((AssistantTurnStatus.Pending, (Guid?)null), (waiting.Status, waiting.LeaseId));
    }

    /// <summary>
    /// En reposo el rescate por minuto (<c>assistant.turn-rescue</c>) no abre transacciones ni escribe registros informativos,
    /// sin depender de filtros en <c>appsettings.json</c> (KAN-426, ADR 0076 §5).
    /// </summary>
    [Fact]
    public async Task An_empty_rescue_pass_writes_no_information_logs()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var logs = new CapturingLoggerProvider();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(logs)));
        using var client = host.CreateClient();
        await using var scope = host.Services.CreateAsyncScope();

        var safetyNet = scope.ServiceProvider.GetRequiredService<ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.BackgroundSafetyNetJob>();
        await safetyNet.RunAsync(Ct);

        Assert.DoesNotContain(logs.Entries, entry =>
            (entry.Category == typeof(AssistantTurnDiscoveryService).FullName
             || entry.Category == typeof(AssistantTurnExecutionService).FullName
             || entry.Category == typeof(ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.AssistantTurnSafetyNetParticipant).FullName
             || entry.Category == typeof(ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs.BackgroundSafetyNetJob).FullName)
            && entry.Level == LogLevel.Information);
    }

    [Fact]
    public async Task Rate_limited_request_before_any_text_retries_once_and_completes_stream()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync();
        var transport = new ScriptedSseTransport(attempt =>
        {
            if (attempt == 1)
                return ScriptedSseTransport.RateLimit(TimeSpan.FromSeconds(1));
            return ScriptedSseTransport.TextSse("msg_retry_ok", "Todo en orden.", stopReason: "end_turn");
        });
        session.Provider.Transport = transport;

        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation), Guid.NewGuid());
        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var terminal = await stream.TerminalAsync(Ct);

        Assert.Equal("done", terminal.Event);
        var result = terminal.Data.Deserialize<AssistantTurnResultResponse>(AssistantTurnTestSession.Json)!;
        Assert.Equal(AssistantMessageStatus.Complete, result.Message.Status);
        Assert.Equal("Todo en orden.", result.Message.Text);
        Assert.Equal(2, transport.Requests);

        using var scope = session.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var quota = await db.Set<AssistantPlatformKeyDailyQuota>().SingleAsync(row => row.UserId == session.Account.UserId, Ct);
        Assert.Equal(1, quota.ConsumedQueries);
        Assert.Equal(0, quota.ReservedQueries);
        var operation = await db.Set<AssistantFinancialOperation>().SingleAsync(row => row.UserId == session.Account.UserId, Ct);
        Assert.Equal(AssistantFinancialState.Completed, operation.State);
        var call = await db.Set<AssistantFinancialCall>().SingleAsync(row => row.OperationId == operation.Id && !row.IsTitle, Ct);
        Assert.Equal(1, call.Sequence);
        Assert.True(call.IsFinal);
    }

    [Fact]
    public async Task Rate_limited_call_after_emitting_text_never_retries()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync();
        var transport = new ScriptedSseTransport(attempt =>
        {
            if (attempt == 1)
                return ScriptedSseTransport.TextAndToolSse("msg_step_1", "Busco tu cuenta... ", "my_account");
            return ScriptedSseTransport.RateLimit(TimeSpan.FromSeconds(1));
        });
        session.Provider.Transport = transport;

        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation), Guid.NewGuid());
        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var terminal = await stream.TerminalAsync(Ct);

        Assert.Equal("error", terminal.Event);
        Assert.Equal(AssistantErrors.ProviderPlatformUnavailableCode, terminal.Data.GetProperty("code").GetString());
        Assert.Equal(2, transport.Requests);
    }

    [Fact]
    public async Task Rate_limited_request_with_long_retry_after_fails_without_waiting_or_retrying()
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("platform");
        var transport = new ScriptedSseTransport(_ => ScriptedSseTransport.RateLimit(TimeSpan.FromSeconds(30)));
        session.Provider.Transport = transport;

        var conversation = await session.ConversationAsync();
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post,
            session.Path + $"/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation), Guid.NewGuid());
        using var response = await session.OpenStreamAsync(send, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var terminal = await stream.TerminalAsync(Ct);

        Assert.Equal("error", terminal.Event);
        Assert.Equal(AssistantErrors.ProviderLimitedCode, terminal.Data.GetProperty("code").GetString());
        Assert.Equal(1, transport.Requests);
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, LogLevel Level)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

        public void Dispose() { }

        private sealed class CapturingLogger(CapturingLoggerProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Entries.Enqueue((category, logLevel));
        }
    }

    private sealed class ScriptedSseTransport(Func<int, Func<string, HttpResponseMessage>> nextResponse) : HttpMessageHandler
    {
        private int _requests;
        internal int Requests => Volatile.Read(ref _requests);

        internal static Func<string, HttpResponseMessage> RateLimit(TimeSpan retryAfter) => _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("""{"type":"error","error":{"type":"rate_limit_error","message":"rate limited"}}""",
                    Encoding.UTF8, "application/json"),
            };
            response.Headers.RetryAfter = new RetryConditionHeaderValue(retryAfter);
            return response;
        };

        internal static Func<string, HttpResponseMessage> TextSse(string id, string text, string stopReason) => model =>
        {
            var events = new StringBuilder();
            AddEvent(events, "message_start", new
            {
                type = "message_start",
                message = new { id, type = "message", role = "assistant", model, content = Array.Empty<object>(), stop_reason = (string?)null, stop_sequence = (string?)null, usage = new { input_tokens = 11, output_tokens = 1 } },
            });
            AddEvent(events, "content_block_start", new { type = "content_block_start", index = 0, content_block = new { type = "text", text = "" } });
            AddEvent(events, "content_block_delta", new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text } });
            AddEvent(events, "content_block_stop", new { type = "content_block_stop", index = 0 });
            AddEvent(events, "message_delta", new { type = "message_delta", delta = new { stop_reason = stopReason, stop_sequence = (string?)null }, usage = new { output_tokens = 5 } });
            AddEvent(events, "message_stop", new { type = "message_stop" });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(events.ToString(), Encoding.UTF8, "text/event-stream") };
        };

        internal static Func<string, HttpResponseMessage> TextAndToolSse(string id, string text, string toolName) => model =>
        {
            var events = new StringBuilder();
            AddEvent(events, "message_start", new
            {
                type = "message_start",
                message = new { id, type = "message", role = "assistant", model, content = Array.Empty<object>(), stop_reason = (string?)null, stop_sequence = (string?)null, usage = new { input_tokens = 11, output_tokens = 1 } },
            });
            AddEvent(events, "content_block_start", new { type = "content_block_start", index = 0, content_block = new { type = "text", text = "" } });
            AddEvent(events, "content_block_delta", new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text } });
            AddEvent(events, "content_block_stop", new { type = "content_block_stop", index = 0 });
            AddEvent(events, "content_block_start", new { type = "content_block_start", index = 1, content_block = new { type = "tool_use", id = "tool_rate_limit_check", name = toolName, input = new { } } });
            AddEvent(events, "content_block_delta", new { type = "content_block_delta", index = 1, delta = new { type = "input_json_delta", partial_json = "{}" } });
            AddEvent(events, "content_block_stop", new { type = "content_block_stop", index = 1 });
            AddEvent(events, "message_delta", new { type = "message_delta", delta = new { stop_reason = "tool_use", stop_sequence = (string?)null }, usage = new { output_tokens = 9 } });
            AddEvent(events, "message_stop", new { type = "message_stop" });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(events.ToString(), Encoding.UTF8, "text/event-stream") };
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var json = JsonDocument.Parse(body);
            var model = json.RootElement.GetProperty("model").GetString() ?? "claude-test";
            var attempt = Interlocked.Increment(ref _requests);
            return nextResponse(attempt)(model);
        }

        private static void AddEvent(StringBuilder events, string name, object data) =>
            events.Append("event: ").Append(name).Append("\ndata: ").Append(JsonSerializer.Serialize(data)).Append("\n\n");
    }
}

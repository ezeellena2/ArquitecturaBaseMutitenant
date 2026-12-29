using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// KAN-120: reintento corto acotado ante HTTP 429 del proveedor únicamente antes de emitir cualquier fragmento de texto,
/// respetando <c>Retry-After</c> corto dentro del plazo restante del turno y sin exponer el cuerpo ni la excepción interna.
/// </summary>
public sealed class AssistantTurnRateLimitRetryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string SensitivePayload = "isolated-rate-limit-secret-payload";

    [Fact]
    public void Classifier_allows_bounded_short_retry_only_on_429_before_text_and_within_cap_and_deadline()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
        var now = clock.GetUtcNow();

        var withDefaultDelay = new HttpRequestException("429", null, HttpStatusCode.TooManyRequests);
        Assert.True(AssistantProviderFailureClassifier.TryGetRetryDelay(withDefaultDelay, 0, false, TimeSpan.FromSeconds(10), out var delay));
        Assert.Equal(AssistantProviderFailureClassifier.DefaultRateLimitRetryDelay, delay);

        var withShortDelta = new HttpRequestException("429", null, HttpStatusCode.TooManyRequests);
        AssistantProviderFailureClassifier.SetRetryAfter(withShortDelta, AssistantProviderFailureClassifier.ReadRetryAfter(new RetryConditionHeaderValue(TimeSpan.FromSeconds(2)), now)!.Value);
        Assert.True(AssistantProviderFailureClassifier.TryGetRetryDelay(withShortDelta, 0, false, TimeSpan.FromSeconds(10), out delay));
        Assert.Equal(TimeSpan.FromSeconds(2), delay);

        var withHttpDate = new HttpRequestException("429", null, HttpStatusCode.TooManyRequests);
        AssistantProviderFailureClassifier.SetRetryAfter(withHttpDate, AssistantProviderFailureClassifier.ReadRetryAfter(new RetryConditionHeaderValue(now.AddSeconds(3)), now)!.Value);
        Assert.True(AssistantProviderFailureClassifier.TryGetRetryDelay(withHttpDate, 0, false, TimeSpan.FromSeconds(10), out delay));
        Assert.Equal(TimeSpan.FromSeconds(3), delay);

        // Once any text has already reached the stream, retrying could duplicate streamed text.
        Assert.False(AssistantProviderFailureClassifier.TryGetRetryDelay(withShortDelta, 0, emittedText: true, TimeSpan.FromSeconds(10), out _));

        // Maximum one retry per call.
        Assert.False(AssistantProviderFailureClassifier.TryGetRetryDelay(withShortDelta, retriesSoFar: 1, emittedText: false, TimeSpan.FromSeconds(10), out _));

        // Retry-After above the short cap (5s) or beyond remaining turn deadline does not retry.
        var tooLong = new HttpRequestException("429", null, HttpStatusCode.TooManyRequests);
        AssistantProviderFailureClassifier.SetRetryAfter(tooLong, TimeSpan.FromSeconds(6));
        Assert.False(AssistantProviderFailureClassifier.TryGetRetryDelay(tooLong, 0, false, TimeSpan.FromSeconds(30), out _));
        Assert.False(AssistantProviderFailureClassifier.TryGetRetryDelay(withShortDelta, 0, false, TimeSpan.FromSeconds(2), out _));

        // Non-429 statuses never enter the 429 retry path.
        Assert.False(AssistantProviderFailureClassifier.TryGetRetryDelay(new HttpRequestException("402", null, HttpStatusCode.PaymentRequired), 0, false, TimeSpan.FromSeconds(10), out _));
        Assert.False(AssistantProviderFailureClassifier.TryGetRetryDelay(new HttpRequestException("503", null, HttpStatusCode.ServiceUnavailable), 0, false, TimeSpan.FromSeconds(10), out _));
        Assert.False(AssistantProviderFailureClassifier.TryGetRetryDelay(new HttpRequestException(HttpRequestError.ConnectionError), 0, false, TimeSpan.FromSeconds(10), out _));
    }

    [Fact]
    public async Task Connect_handler_captures_short_retry_after_on_429_without_exposing_body_or_inner_exception()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
        var transportHandler = new AssistantProviderConnectHandler
        {
            InnerHandler = new StaticResponseHandler((_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Content = new StringContent($$$"""{"type":"error","error":{"type":"rate_limit_error","message":"{{{SensitivePayload}}}"}}""", Encoding.UTF8, "application/json"),
                };
                response.Headers.RetryAfter = new RetryConditionHeaderValue(clock.GetUtcNow().AddSeconds(3));
                return Task.FromResult(response);
            }),
        };
        using var transport = new HttpClient(transportHandler);
        using var client = AnthropicChatClientBuilder.Build("isolated-key", "isolated-model", AssistantEffort.Low, 64,
            transport, TimeSpan.FromSeconds(10), clock);

        var failure = await Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            await foreach (var _ in client.GetStreamingResponseAsync([new ChatMessage(ChatRole.User, "Hola")], cancellationToken: Ct)) { }
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, failure.StatusCode);
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain(SensitivePayload, failure.ToString(), StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromSeconds(3), AssistantProviderFailureClassifier.GetRetryAfter(failure));
    }

    [Fact]
    public async Task Stream_retries_once_after_short_retry_after_when_429_happens_before_any_text()
    {
        var clock = new ManualClock();
        var worker = CreateWorker(clock);
        var attempt = 0;
        var client = new ScriptedChatClient(_ =>
        {
            attempt++;
            if (attempt == 1)
                return ScriptedOutcome.RateLimited(TimeSpan.FromSeconds(1));
            return ScriptedOutcome.TextOnly(["Hola ", "mundo"]);
        });
        var run = CreateTurnRun(clock.GetUtcNow().UtcDateTime.AddMinutes(3));
        var outcome = new AssistantTurnRunner.TurnOutcome();
        using var execution = new CancellationTokenSource();
        var emittedText = false;

        var streaming = worker.StreamWithRetryAsync(run, client, [.. run.Turn.Messages], outcome, execution,
            () => emittedText, () => emittedText = true);

        await clock.WaitForTimerAsync(Ct);
        Assert.Equal(1, attempt);
        Assert.False(streaming.IsCompleted);

        clock.Advance(TimeSpan.FromMilliseconds(999));
        await Task.Yield();
        Assert.Equal(1, attempt);

        clock.Advance(TimeSpan.FromMilliseconds(1));
        var (updates, _, pendingDelta) = await streaming.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Equal(2, attempt);
        Assert.True(emittedText);
        Assert.True(outcome.IsComplete);
        Assert.Equal("Hola mundo", string.Concat(updates.SelectMany(update => update.Contents).OfType<TextContent>().Select(item => item.Text)));
        Assert.Equal("mundo", pendingDelta);
    }

    [Fact]
    public async Task Stream_stops_after_one_retry_when_second_attempt_also_returns_429()
    {
        var clock = new ManualClock();
        var worker = CreateWorker(clock);
        var attempt = 0;
        var client = new ScriptedChatClient(_ =>
        {
            attempt++;
            return ScriptedOutcome.RateLimited(TimeSpan.FromSeconds(1));
        });
        var run = CreateTurnRun(clock.GetUtcNow().UtcDateTime.AddMinutes(3));
        var outcome = new AssistantTurnRunner.TurnOutcome();
        using var execution = new CancellationTokenSource();
        var emittedText = false;

        var streaming = worker.StreamWithRetryAsync(run, client, [.. run.Turn.Messages], outcome, execution,
            () => emittedText, () => emittedText = true);

        await clock.WaitForTimerAsync(Ct);
        Assert.Equal(1, attempt);
        clock.Advance(TimeSpan.FromSeconds(1));

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => streaming.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(HttpStatusCode.TooManyRequests, failure.StatusCode);
        Assert.Equal(2, attempt);
    }

    [Fact]
    public async Task Stream_does_not_retry_when_429_happens_after_emitting_a_text_fragment()
    {
        var clock = new ManualClock();
        var worker = CreateWorker(clock);
        var attempt = 0;
        var client = new ScriptedChatClient(_ =>
        {
            attempt++;
            return ScriptedOutcome.PartialTextThenRateLimited("Primer fragmento", TimeSpan.FromMilliseconds(200));
        });
        var run = CreateTurnRun(clock.GetUtcNow().UtcDateTime.AddMinutes(3));
        var outcome = new AssistantTurnRunner.TurnOutcome();
        using var execution = new CancellationTokenSource();
        var emittedText = false;

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() =>
            worker.StreamWithRetryAsync(run, client, [.. run.Turn.Messages], outcome, execution,
                () => emittedText, () => emittedText = true).WaitAsync(TimeSpan.FromSeconds(5), Ct));

        Assert.Equal(HttpStatusCode.TooManyRequests, failure.StatusCode);
        Assert.True(emittedText);
        Assert.Equal(1, attempt);
    }

    /// <summary>
    /// Un intento que ya recibió algo del proveedor (el uso o el razonamiento, aunque todavía no haya texto) pudo cobrarse: no se
    /// repite, aunque el 429 llegue enseguida y pida esperar cero.
    /// </summary>
    [Fact]
    public async Task Stream_does_not_retry_when_429_happens_after_a_usage_update_without_text()
    {
        var clock = new ManualClock();
        var worker = CreateWorker(clock);
        var attempt = 0;
        var client = new ScriptedChatClient(_ =>
        {
            attempt++;
            return ScriptedOutcome.UsageThenRateLimited(TimeSpan.Zero);
        });
        var run = CreateTurnRun(clock.GetUtcNow().UtcDateTime.AddMinutes(3));
        var outcome = new AssistantTurnRunner.TurnOutcome();
        using var execution = new CancellationTokenSource();
        var emittedText = false;

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() =>
            worker.StreamWithRetryAsync(run, client, [.. run.Turn.Messages], outcome, execution,
                () => emittedText, () => emittedText = true).WaitAsync(TimeSpan.FromSeconds(5), Ct));

        Assert.Equal(HttpStatusCode.TooManyRequests, failure.StatusCode);
        Assert.False(emittedText);
        Assert.Equal(1, attempt);
    }

    [Fact]
    public async Task Stream_does_not_retry_when_retry_after_exceeds_the_short_limit()
    {
        var clock = new ManualClock();
        var worker = CreateWorker(clock);
        var attempt = 0;
        var client = new ScriptedChatClient(_ =>
        {
            attempt++;
            return ScriptedOutcome.RateLimited(TimeSpan.FromSeconds(10));
        });
        var run = CreateTurnRun(clock.GetUtcNow().UtcDateTime.AddMinutes(3));
        var outcome = new AssistantTurnRunner.TurnOutcome();
        using var execution = new CancellationTokenSource();
        var emittedText = false;

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() =>
            worker.StreamWithRetryAsync(run, client, [.. run.Turn.Messages], outcome, execution,
                () => emittedText, () => emittedText = true).WaitAsync(TimeSpan.FromSeconds(5), Ct));

        Assert.Equal(HttpStatusCode.TooManyRequests, failure.StatusCode);
        Assert.Equal(1, attempt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stream_does_not_resend_after_the_wait_when_the_turn_is_no_longer_authorized(bool onlyHelpRevoked)
    {
        var clock = new ManualClock();
        var worker = CreateWorker(clock);
        var attempt = 0;
        var client = new ScriptedChatClient(_ =>
        {
            attempt++;
            return attempt == 1 ? ScriptedOutcome.RateLimited(TimeSpan.FromSeconds(1)) : ScriptedOutcome.TextOnly(["Hola"]);
        });
        // Mientras espera el Retry-After, la persona detiene el turno o solo pierde una guía de la oferta.
        var run = CreateTurnRun(clock.GetUtcNow().UtcDateTime.AddMinutes(3), new SucceedingTurnService(authorized: onlyHelpRevoked));
        if (onlyHelpRevoked)
        {
            var empty = System.Collections.ObjectModel.ReadOnlySet<string>.Empty;
            var offer = new AssistantToolOffer(new HashSet<string> { "help_article" }, new HashSet<string> { "business.roles" }, empty, empty);
            run = run with { Turn = run.Turn with { Offer = offer } };
        }
        var outcome = new AssistantTurnRunner.TurnOutcome();
        using var execution = new CancellationTokenSource();
        var emittedText = false;

        var streaming = worker.StreamWithRetryAsync(run, client, [.. run.Turn.Messages], outcome, execution,
            () => emittedText, () => emittedText = true);
        await clock.WaitForTimerAsync(Ct);
        clock.Advance(TimeSpan.FromSeconds(1));

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => streaming.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(HttpStatusCode.TooManyRequests, failure.StatusCode);
        Assert.Equal(1, attempt);
    }

    private static AssistantTurnRunner CreateWorker(TimeProvider clock)
    {
        var scopes = new EmptyScopeFactory();
        var keyRing = new AiKeyRingReadiness(scopes, NullLogger<AiKeyRingReadiness>.Instance);
        return new AssistantTurnRunner(scopes, clock, Options.Create(new AssistantOptions()), keyRing, NullLogger<AssistantTurnRunner>.Instance);
    }

    private static AssistantTurnRunner.TurnRun CreateTurnRun(DateTime deadlineAtUtc, SucceedingTurnService? service = null)
    {
        var actor = new ExecutionActor(Guid.CreateVersion7(), Access.Consumer, null, "es-AR", "America/Argentina/Buenos_Aires");
        var discovery = new AssistantTurnDiscovery(Guid.CreateVersion7(), actor, true);
        var binding = new AssistantChatBinding(AssistantMode.PlatformKey, Guid.CreateVersion7(), "claude-test", AssistantEffort.Low);
        var lease = Guid.CreateVersion7();
        var execution = new AssistantTurnExecution(discovery.TurnId, lease, [new ChatMessage(ChatRole.User, "Hola")],
            Array.Empty<AITool>(), binding, false, Guid.CreateVersion7(), null, deadlineAtUtc);
        return new AssistantTurnRunner.TurnRun(new EmptyServiceProvider(), service ?? new SucceedingTurnService(), discovery, execution, lease);
    }

    private sealed class ManualClock : TimeProvider
    {
        private readonly FakeTimeProvider _inner = new(new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero));
        private TaskCompletionSource _timerCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override DateTimeOffset GetUtcNow() => _inner.GetUtcNow();
        public override long GetTimestamp() => _inner.GetTimestamp();
        public override long TimestampFrequency => _inner.TimestampFrequency;
        public override TimeZoneInfo LocalTimeZone => _inner.LocalTimeZone;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = _inner.CreateTimer(callback, state, dueTime, period);
            _timerCreated.TrySetResult();
            return timer;
        }

        public async Task WaitForTimerAsync(CancellationToken ct)
        {
            await _timerCreated.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            _timerCreated = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        public void Advance(TimeSpan delta) => _inner.Advance(delta);
    }

    private sealed record ScriptedOutcome(string[]? PrefixFragments, HttpStatusCode? FailureStatus, TimeSpan? RetryAfter, bool UsageFirst = false)
    {
        public static ScriptedOutcome TextOnly(string[] fragments) => new(fragments, null, null);
        public static ScriptedOutcome RateLimited(TimeSpan retryAfter) => new(null, HttpStatusCode.TooManyRequests, retryAfter);
        public static ScriptedOutcome PartialTextThenRateLimited(string prefix, TimeSpan retryAfter) => new([prefix], HttpStatusCode.TooManyRequests, retryAfter);
        public static ScriptedOutcome UsageThenRateLimited(TimeSpan retryAfter) => new(null, HttpStatusCode.TooManyRequests, retryAfter, UsageFirst: true);
    }

    private sealed class ScriptedChatClient(Func<int, ScriptedOutcome> nextOutcome) : IChatClient
    {
        private int _call;
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var outcome = nextOutcome(Interlocked.Increment(ref _call));
            if (outcome.UsageFirst)
                yield return new ChatResponseUpdate(ChatRole.Assistant, [new UsageContent(new UsageDetails { InputTokenCount = 11, OutputTokenCount = 1 })]);
            if (outcome.PrefixFragments is { } fragments)
            {
                foreach (var fragment in fragments)
                    yield return new ChatResponseUpdate(ChatRole.Assistant, fragment);
            }
            if (outcome.FailureStatus is { } status)
            {
                await Task.Yield();
                var failure = new HttpRequestException($"HTTP {(int)status}", null, status);
                if (outcome.RetryAfter is { } retryAfter)
                    AssistantProviderFailureClassifier.SetRetryAfter(failure, retryAfter);
                throw failure;
            }
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed class StaticResponseHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class SucceedingTurnService(bool authorized = true) : IAssistantTurnService
    {
        public Task<Result<AssistantTurnExecution>> ClaimAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> BeginCallAsync(Guid turnId, Guid leaseId, int sequence, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<AssistantTitleCall?>> BeginTitleAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> FinishTitleAsync(Guid turnId, Guid leaseId, uint conversationVersion, string? title, AssistantCallUsage? usage, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> HeartbeatAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> CheckpointAsync(Guid turnId, Guid leaseId, string? delta, AssistantCallUsage? usage, bool callEnded, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> RecoverAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> RecordToolAsync(Guid turnId, Guid leaseId, string key, AssistantToolState state, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<AssistantToolExecution>> ExecuteToolAsync(Guid turnId, Guid leaseId, string key, JsonElement arguments, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> CompleteAsync(Guid turnId, Guid leaseId, string status, string? code, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<bool>> CheckExecutionAsync(Guid turnId, Guid leaseId, CancellationToken ct) => Task.FromResult(Result.Success(authorized));
        public Task<Result<AssistantTurnExecution>> RefreshToolsAsync(AssistantTurnExecution turn, CancellationToken ct) =>
            Task.FromResult(Result.Success(turn.Offer is { } offer
                ? turn with { Offer = offer with { Topics = System.Collections.ObjectModel.ReadOnlySet<string>.Empty } }
                : turn));
        public Task<Result<AssistantTurnRead>> ReadAsync(Guid turnId, int afterSequence, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<IdempotentReplayResponse>> ReplayAsync(IdempotentReference reference, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class EmptyScopeFactory : IServiceScopeFactory, IServiceScope
    {
        public IServiceProvider ServiceProvider { get; } = new EmptyServiceProvider();
        public IServiceScope CreateScope() => this;
        public void Dispose() { }
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}

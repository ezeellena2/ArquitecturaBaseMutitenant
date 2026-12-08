using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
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
/// KAN-75: el worker agrupa los fragmentos del proveedor en checkpoints (el primer texto enseguida, después cada 250 ms o al
/// juntar 4.096 caracteres), con un reloj de prueba y sin base; y si el plazo o el apagado cortan justo al cerrar el stream,
/// guarda antes lo ya recibido: el final del texto y el uso del cierre, que llega sin texto.
/// </summary>
public sealed class AssistantTurnStreamCheckpointTests
{
    [Fact]
    public async Task Fragments_are_checkpointed_at_once_first_and_then_every_250_ms_or_4096_characters()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock);
        var service = new RecordingTurnService();
        var run = CreateTurnRun(clock, service);
        var big = new string('x', AssistantTurnRunner.CheckpointMaxCharacters - 1);
        var client = new ScriptedChatClient(
        [
            Step.Usage(input: 17, output: 1),
            Step.Text("a"),
            Step.Text("b", after: TimeSpan.FromMilliseconds(100)),
            Step.Text("c", after: TimeSpan.FromMilliseconds(149)),
            Step.Text("d", after: TimeSpan.FromMilliseconds(1)),
            Step.Text(big),
            Step.Text("y"),
            Step.Text("z", after: TimeSpan.FromMilliseconds(10)),
            Step.Usage(input: null, output: 25),
        ], clock);
        using var execution = new CancellationTokenSource();
        var emitted = false;

        var (_, counts, pending) = await worker.StreamWithRetryAsync(run, client, [.. run.Turn.Messages],
            new AssistantTurnRunner.TurnOutcome(), execution, () => emitted, () => emitted = true);

        // El primero sale enseguida; «b» y «c» esperan (249 ms); «d» cumple los 250 ms; el texto largo espera hasta juntar 4.096.
        Assert.Equal(["a", "bcd", big + "y"], service.Checkpoints.Select(checkpoint => checkpoint.Delta));
        Assert.All(service.Checkpoints, checkpoint => Assert.False(checkpoint.Ended));
        Assert.Equal(1, service.Checkpoints[0].Usage!.OutputTokens);
        // Lo último queda para cerrar el paso, con el uso del cierre, que llegó sin texto.
        Assert.Equal("z", pending);
        Assert.Equal(17, counts!.InputTokens);
        Assert.Equal(25, counts.OutputTokens);
    }

    [Fact]
    public async Task A_cut_right_at_the_end_of_the_stream_saves_the_pending_text_and_the_final_usage_before_closing()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock);
        var service = new RecordingTurnService();
        var run = CreateTurnRun(clock, service);
        using var execution = new CancellationTokenSource();
        // El plazo vence justo después del último fragmento, el del uso del cierre, y el stream termina sin error.
        var client = new ScriptedChatClient([Step.Usage(17, 1), Step.Text("Hola"), Step.Text(" mundo"), Step.Usage(null, 25)], clock,
            atEnd: execution.Cancel);
        var outcome = new AssistantTurnRunner.TurnOutcome();

        await worker.RunCallsAsync(run, client, outcome, execution);

        Assert.Equal(2, service.Checkpoints.Count);
        var last = service.Checkpoints[^1];
        Assert.Equal(" mundo", last.Delta);
        Assert.Equal(17, last.Usage!.InputTokens);
        Assert.Equal(25, last.Usage.OutputTokens);
        Assert.True(last.Ended);
        Assert.False(last.Cancelled);
        // El paso salió y se cobra: el turno se cierra como incierto.
        Assert.False(outcome.IsComplete);
        Assert.Equal(AssistantErrors.ProviderUncertainCode, outcome.Code);
    }

    [Fact]
    public async Task A_failed_checkpoint_closes_the_step_without_another_write()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock);
        var service = new RecordingTurnService(checkpointFailure: AssistantErrors.TurnInProgress);
        var run = CreateTurnRun(clock, service);
        using var execution = new CancellationTokenSource();
        var client = new ScriptedChatClient([Step.Usage(17, 1), Step.Text("Hola"), Step.Usage(null, 25)], clock);
        var outcome = new AssistantTurnRunner.TurnOutcome();

        await worker.RunCallsAsync(run, client, outcome, execution);

        Assert.Single(service.Checkpoints);
        Assert.Equal(AssistantErrors.TurnInProgress.Code, outcome.Code);
    }

    private static AssistantTurnRunner CreateWorker(TimeProvider clock)
    {
        var scopes = new EmptyScopeFactory();
        var keyRing = new AiKeyRingReadiness(scopes, NullLogger<AiKeyRingReadiness>.Instance);
        return new AssistantTurnRunner(scopes, clock, Options.Create(new AssistantOptions()), keyRing, NullLogger<AssistantTurnRunner>.Instance);
    }

    private static AssistantTurnRunner.TurnRun CreateTurnRun(TimeProvider clock, IAssistantTurnService service)
    {
        var actor = new ExecutionActor(Guid.CreateVersion7(), Access.Consumer, null, "es-AR", "America/Argentina/Buenos_Aires");
        var discovery = new AssistantTurnDiscovery(Guid.CreateVersion7(), actor, true);
        var binding = new AssistantChatBinding(AssistantMode.PlatformKey, Guid.CreateVersion7(), "claude-test", AssistantEffort.Low);
        var lease = Guid.CreateVersion7();
        var execution = new AssistantTurnExecution(discovery.TurnId, lease, [new ChatMessage(ChatRole.User, "Hola")],
            Array.Empty<AITool>(), binding, false, Guid.CreateVersion7(), null, clock.GetUtcNow().UtcDateTime.AddMinutes(3));
        return new AssistantTurnRunner.TurnRun(new EmptyServiceProvider(), service, discovery, execution, lease);
    }

    private sealed record Step(string? Fragment, long? InputTokens, long? OutputTokens, TimeSpan After)
    {
        public static Step Text(string text, TimeSpan after = default) => new(text, null, null, after);
        public static Step Usage(long? input, long output) => new(null, input, output, TimeSpan.Zero);
    }

    /// <summary>Cada paso adelanta el reloj y entrega un fragmento de texto o uno de uso, como el adaptador del proveedor.</summary>
    private sealed class ScriptedChatClient(IReadOnlyList<Step> steps, FakeTimeProvider clock, Action? atEnd = null) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var step in steps)
            {
                await Task.Yield();
                clock.Advance(step.After);
                yield return step.Fragment is { } text
                    ? new ChatResponseUpdate(ChatRole.Assistant, text)
                    : new ChatResponseUpdate(ChatRole.Assistant,
                        [new UsageContent(new UsageDetails { InputTokenCount = step.InputTokens, OutputTokenCount = step.OutputTokens })]);
            }
            atEnd?.Invoke();
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    private sealed record Checkpoint(string? Delta, AssistantCallUsage? Usage, bool Ended, bool Cancelled);

    private sealed class RecordingTurnService(Error? checkpointFailure = null) : IAssistantTurnService
    {
        internal List<Checkpoint> Checkpoints { get; } = [];

        public Task<Result> CheckpointAsync(Guid turnId, Guid leaseId, string? delta, AssistantCallUsage? usage, bool callEnded, CancellationToken ct)
        {
            Checkpoints.Add(new(delta, usage, callEnded, ct.IsCancellationRequested));
            return Task.FromResult(checkpointFailure is { } failure ? Result.Failure(failure) : Result.Success());
        }

        public Task<Result<bool>> CheckExecutionAsync(Guid turnId, Guid leaseId, CancellationToken ct) => Task.FromResult(Result.Success(true));
        public Task<Result> BeginCallAsync(Guid turnId, Guid leaseId, int sequence, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result<AssistantTurnExecution>> ClaimAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<AssistantTitleCall?>> BeginTitleAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> FinishTitleAsync(Guid turnId, Guid leaseId, uint conversationVersion, string? title, AssistantCallUsage? usage, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> HeartbeatAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> RecoverAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> RecordToolAsync(Guid turnId, Guid leaseId, string key, AssistantToolState state, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<AssistantToolExecution>> ExecuteToolAsync(Guid turnId, Guid leaseId, string key, JsonElement arguments, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> CompleteAsync(Guid turnId, Guid leaseId, string status, string? code, CancellationToken ct) => throw new NotSupportedException();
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

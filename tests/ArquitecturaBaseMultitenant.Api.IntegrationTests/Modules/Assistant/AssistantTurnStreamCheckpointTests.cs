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

    [Theory]
    [InlineData("Armame un formulario para el depósito", false, "form", AssistantHomeAuthoringKind.Form)]
    [InlineData("Armame un catálogo de proveedores", true, "catalog", AssistantHomeAuthoringKind.Catalog)]
    [InlineData("Sumale la fecha a la propuesta", false, "continue", AssistantHomeAuthoringKind.Continue)]
    public async Task A_free_request_resumes_the_same_turn_at_the_next_checkpointed_call(string request, bool audio,
        string intent, AssistantHomeAuthoringKind kind)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock, homeAuthoringWritesEnabled: true);
        var service = new RecordingTurnService();
        var initial = CreateTurnRun(clock, service, business: true);
        var handoff = AIFunctionFactory.CreateDeclaration(AssistantHomeAuthoringTool.Name, "Choose authoring intent",
            JsonSerializer.SerializeToElement(new { type = "object" }));
        var message = new AssistantMessageResponse(Guid.NewGuid(), AssistantMessageRole.User, audio ? string.Empty : request,
            AssistantMessageStatus.Complete, clock.GetUtcNow().UtcDateTime, 0, [], [], null)
        {
            Audio = audio ? new(Guid.NewGuid(), request) : null,
        };
        var run = initial with { Turn = initial.Turn with { Tools = [handoff], Messages = [new(ChatRole.User, message.PromptText())] } };
        var qualified = run.Turn with
        {
            Binding = run.Turn.Binding with { ProviderModelId = "qualified", OffersAuthoring = true },
            Tools = [],
            StartCallSequence = 2,
        };
        service.Continuation = qualified;
        using var execution = new CancellationTokenSource();
        using var ordinary = new ScriptedChatClient([Step.Usage(17, 1), Step.Tool(intent)], clock);
        using var author = new ScriptedChatClient([Step.Text("Borrador listo"), Step.Usage(19, 8)], clock);
        var outcome = new AssistantTurnRunner.TurnOutcome();

        var next = await worker.RunCallsAsync(run, ordinary, outcome, execution);
        Assert.Same(qualified, next);
        Assert.Equal((run.Turn.TurnId, run.Lease, 1, kind), service.Handoff);
        var completed = await worker.RunCallsAsync(run with { Turn = next! }, author, outcome, execution);

        Assert.Null(completed);
        Assert.Equal([1, 2], service.Started);
        Assert.Equal(request, Assert.Single(ordinary.Received!).Text);
        Assert.Equal(request, Assert.Single(author.Received!).Text);
        Assert.Contains(service.Checkpoints, checkpoint => checkpoint.Delta == "Borrador listo");
        Assert.True(outcome.IsComplete);
    }

    [Fact]
    public async Task An_ordinary_question_ends_with_its_first_model_even_when_the_handoff_tool_is_available()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock, homeAuthoringWritesEnabled: true);
        var service = new RecordingTurnService();
        var initial = CreateTurnRun(clock, service, business: true);
        var handoff = AIFunctionFactory.CreateDeclaration(AssistantHomeAuthoringTool.Name, "Choose authoring intent",
            JsonSerializer.SerializeToElement(new { type = "object" }));
        var run = initial with { Turn = initial.Turn with { Tools = [handoff] } };
        using var execution = new CancellationTokenSource();
        using var ordinary = new ScriptedChatClient([Step.Text("Respuesta normal"), Step.Usage(17, 6)], clock);
        var outcome = new AssistantTurnRunner.TurnOutcome();

        Assert.Null(await worker.RunCallsAsync(run, ordinary, outcome, execution));
        Assert.Null(service.Handoff);
        Assert.Equal([1], service.Started);
        Assert.True(outcome.IsComplete);
    }

    [Fact]
    public async Task An_ordinary_turn_without_the_sealed_tool_cannot_start_authoring()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock);
        var service = new RecordingTurnService();
        var run = CreateTurnRun(clock, service);
        using var execution = new CancellationTokenSource();
        using var client = new ScriptedChatClient([Step.Usage(17, 1), Step.Tool("form")], clock);
        var outcome = new AssistantTurnRunner.TurnOutcome();

        Assert.Null(await worker.RunCallsAsync(run, client, outcome, execution));
        Assert.Null(service.Handoff);
        Assert.Equal([1], service.Started);
        Assert.Equal(AssistantErrors.QuickQueryNotAvailable.Code, outcome.Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_previous_catalog_read_is_checked_before_another_provider_call(bool revokeDuringCheckpoint)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock);
        var service = new RecordingTurnService
        {
            MayForwardAuthoring = revokeDuringCheckpoint,
            RevokeBeforeProviderAt = revokeDuringCheckpoint ? 2 : null,
        };
        var initial = CreateTurnRun(clock, service, business: true);
        const string key = "read_catalogs";
        var read = AIFunctionFactory.CreateDeclaration(key, "Read catalogs", JsonSerializer.SerializeToElement(new { type = "object" }));
        var run = initial with
        {
            Turn = initial.Turn with
            {
                Tools = [read],
                OfferedAuthoring = new HashSet<string>(StringComparer.Ordinal) { key, "propose_form" },
                Binding = initial.Turn.Binding with { OffersAuthoring = true },
            },
        };
        using var execution = new CancellationTokenSource();
        using var client = new ScriptedChatClient([Step.Usage(17, 1), Step.ReadCatalogs()], clock);
        var outcome = new AssistantTurnRunner.TurnOutcome();

        Assert.Null(await worker.RunCallsAsync(run, client, outcome, execution));

        Assert.Equal(revokeDuringCheckpoint ? [key, key] : [key], service.ForwardedAuthoring);
        Assert.Equal(revokeDuringCheckpoint ? [1, 2] : [1], service.Started);
        Assert.Equal(1, client.InvocationCount);
        Assert.Equal(AssistantErrors.QuickQueryNotAvailable.Code, outcome.Code);
    }

    [Fact]
    public async Task A_document_withdrawn_after_the_checkpoint_never_reaches_the_first_provider_call()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var worker = CreateWorker(clock);
        var service = new RecordingTurnService { MayForwardAuthoring = true, RevokeBeforeProviderAt = 1 };
        var initial = CreateTurnRun(clock, service, business: true);
        var run = initial with { Turn = initial.Turn with { DocumentAuthoringPermissions = ["propose_form", "read_forms"] } };
        using var execution = new CancellationTokenSource();
        using var client = new ScriptedChatClient([Step.Text("No debería llegar al modelo")], clock);
        var outcome = new AssistantTurnRunner.TurnOutcome();

        Assert.Null(await worker.RunCallsAsync(run, client, outcome, execution));

        Assert.Equal(2, service.ForwardedAuthoring.Count(key => key == "propose_form"));
        Assert.Equal(2, service.ForwardedAuthoring.Count(key => key == "read_forms"));
        Assert.Equal([1], service.Started);
        Assert.Equal(0, client.InvocationCount);
        Assert.Equal(AssistantErrors.QuickQueryNotAvailable.Code, outcome.Code);
    }

    private static AssistantTurnRunner CreateWorker(TimeProvider clock, bool homeAuthoringWritesEnabled = false)
    {
        var scopes = new EmptyScopeFactory();
        var keyRing = new AiKeyRingReadiness(scopes, NullLogger<AiKeyRingReadiness>.Instance);
        return new AssistantTurnRunner(scopes, clock, Options.Create(new AssistantOptions
        {
            Authoring = new() { HomeHandoffWritesEnabled = homeAuthoringWritesEnabled },
        }), keyRing, NullLogger<AssistantTurnRunner>.Instance);
    }

    private static AssistantTurnRunner.TurnRun CreateTurnRun(TimeProvider clock, IAssistantTurnService service, bool business = false)
    {
        var actor = new ExecutionActor(Guid.CreateVersion7(), business ? Access.Business : Access.Consumer,
            business ? Guid.CreateVersion7() : null, "es-AR", "America/Argentina/Buenos_Aires");
        var discovery = new AssistantTurnDiscovery(Guid.CreateVersion7(), actor, true);
        var binding = new AssistantChatBinding(AssistantMode.PlatformKey, Guid.CreateVersion7(), "claude-test", AssistantEffort.Low);
        var lease = Guid.CreateVersion7();
        var execution = new AssistantTurnExecution(discovery.TurnId, lease, [new ChatMessage(ChatRole.User, "Hola")],
            Array.Empty<AITool>(), binding, false, Guid.CreateVersion7(), null, clock.GetUtcNow().UtcDateTime.AddMinutes(3));
        return new AssistantTurnRunner.TurnRun(new EmptyServiceProvider(), service, discovery, execution, lease);
    }

    private sealed record Step(string? Fragment, long? InputTokens, long? OutputTokens, TimeSpan After, FunctionCallContent? Function = null)
    {
        public static Step Text(string text, TimeSpan after = default) => new(text, null, null, after);
        public static Step Usage(long? input, long output) => new(null, input, output, TimeSpan.Zero);
        public static Step Tool(string intent) => new(null, null, null, TimeSpan.Zero,
            new FunctionCallContent("request", AssistantHomeAuthoringTool.Name, new Dictionary<string, object?> { ["intent"] = intent }));
        public static Step ReadCatalogs() => new(null, null, null, TimeSpan.Zero,
            new FunctionCallContent("read", "read_catalogs", new Dictionary<string, object?> { ["page"] = 1 }));
    }

    /// <summary>Cada paso adelanta el reloj y entrega un fragmento de texto o uno de uso, como el adaptador del proveedor.</summary>
    private sealed class ScriptedChatClient(IReadOnlyList<Step> steps, FakeTimeProvider clock, Action? atEnd = null) : IChatClient
    {
        internal IReadOnlyList<ChatMessage>? Received { get; private set; }
        internal int InvocationCount { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Received = messages.ToArray();
            InvocationCount++;
            foreach (var step in steps)
            {
                await Task.Yield();
                clock.Advance(step.After);
                if (step.Function is { } function)
                {
                    yield return new ChatResponseUpdate(ChatRole.Assistant, [function]);
                    continue;
                }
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
        internal List<int> Started { get; } = [];
        internal List<string> ForwardedAuthoring { get; } = [];
        internal bool MayForwardAuthoring { get; set; } = true;
        internal int? RevokeBeforeProviderAt { get; init; }
        internal AssistantTurnExecution? Continuation { get; set; }
        internal (Guid TurnId, Guid LeaseId, int Sequence, AssistantHomeAuthoringKind Kind)? Handoff { get; private set; }

        public Task<Result> CheckpointAsync(Guid turnId, Guid leaseId, string? delta, AssistantCallUsage? usage, bool callEnded, CancellationToken ct)
        {
            Checkpoints.Add(new(delta, usage, callEnded, ct.IsCancellationRequested));
            return Task.FromResult(checkpointFailure is { } failure ? Result.Failure(failure) : Result.Success());
        }

        public Task<Result<bool>> CheckExecutionAsync(Guid turnId, Guid leaseId, CancellationToken ct) => Task.FromResult(Result.Success(true));
        public Task<Result<bool>> CanForwardAuthoringAsync(Guid turnId, Guid leaseId, IReadOnlySet<string> keys, CancellationToken ct)
        {
            ForwardedAuthoring.AddRange(keys);
            return Task.FromResult(Result.Success(MayForwardAuthoring));
        }
        public Task<Result> StartHomeAuthoringAsync(Guid turnId, Guid leaseId, int sequence, AssistantHomeAuthoringKind kind, CancellationToken ct)
        {
            Assert.True(Checkpoints[^1].Ended);
            Handoff = (turnId, leaseId, sequence, kind);
            return Task.FromResult(Result.Success());
        }
        public Task<Result> BeginCallAsync(Guid turnId, Guid leaseId, int sequence, CancellationToken ct)
        {
            Started.Add(sequence);
            if (sequence == RevokeBeforeProviderAt) MayForwardAuthoring = false;
            return Task.FromResult(Result.Success());
        }
        public Task<Result<AssistantTurnExecution>> ClaimAsync(Guid turnId, Guid leaseId, CancellationToken ct) =>
            Task.FromResult(Result.Success(Continuation ?? throw new InvalidOperationException("The turn has no checkpoint.")));
        public Task<Result<AssistantTitleCall?>> BeginTitleAsync(Guid turnId, Guid leaseId, CancellationToken ct) =>
            Task.FromResult(Result.Success<AssistantTitleCall?>(null));
        public Task<Result> FinishTitleAsync(Guid turnId, Guid leaseId, uint conversationVersion, string? title, AssistantCallUsage? usage, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> HeartbeatAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> RecoverAsync(Guid turnId, Guid leaseId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> RecordToolAsync(Guid turnId, Guid leaseId, string key, AssistantToolState state, CancellationToken ct) =>
            Task.FromResult(Result.Success());
        public Task<Result<AssistantToolExecution>> ExecuteToolAsync(Guid turnId, Guid leaseId, string key, JsonElement arguments, CancellationToken ct) =>
            Task.FromResult(Result.Success(new AssistantToolExecution("""{"name":"Catálogo reservado"}""", [])));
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

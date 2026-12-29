using System.Globalization;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Ejecutor durable de un turno del Asistente despertado por RabbitMQ (<c>assistant.execute-turn</c>) o por rescate
/// (KAN-426, ADR 0076 §4). El descubrimiento con <c>FOR UPDATE SKIP LOCKED</c> es la autoridad y el ciclo de vida del
/// pedido HTTP nunca cancela el turno.
/// </summary>
internal sealed partial class AssistantTurnRunner(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    IOptions<AssistantOptions> options,
    AiKeyRingReadiness keyRing,
    ILogger<AssistantTurnRunner> logger,
    IAssistantTurnNotifier? notifier = null) : IAssistantTurnRunner
{
    // KAN-75: agrupa deltas en memoria antes de escribir un checkpoint (250 ms o tope de caracteres); el primer texto
    // sale enseguida para no demorar la primera respuesta en pantalla.
    internal static readonly TimeSpan CheckpointInterval = TimeSpan.FromMilliseconds(250);
    internal const int CheckpointMaxCharacters = 4_096;

    public async Task RunAsync(Guid turnId, CancellationToken cancellationToken)
    {
        // 0064 §11: una copia con otro anillo, o que todavía no lo pudo comprobar, no toma turnos.
        if (!await keyRing.MatchesAsync(cancellationToken)) return;

        AssistantTurnDiscovery? candidate;
        AssistantChannelExpiryRow? expired = null;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var reserved = await discovery.ServiceProvider.GetRequiredService<IAssistantTurnDiscoveryService>()
                .ReserveAsync(turnId, cancellationToken);
            if (reserved.IsFailure) return;
            candidate = reserved.Value;
            if (candidate is null)
                expired = await discovery.ServiceProvider.GetRequiredService<IAssistantChannelWorkRepository>()
                    .FindExpiredAsync(turnId, clock.GetUtcNow().UtcDateTime, cancellationToken);
        }

        if (candidate is not null) await ProcessCandidateAsync(candidate, cancellationToken);
        else if (expired is not null) await RecoverExpiredChannelAsync(expired, cancellationToken);
    }

    private async Task RecoverExpiredChannelAsync(AssistantChannelExpiryRow expired, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TenantJobRunner>().RunAsync([expired.TenantId], async (services, token) =>
        {
            var result = await services.GetRequiredService<IAssistantChannelExpiryService>().ExpireAsync(expired, token);
            if (result.IsFailure) LogFailure(logger, result.Error.Code);
        }, ct);
    }

    internal async Task ProcessCandidateAsync(AssistantTurnDiscovery candidate, CancellationToken hostToken)
    {
        // 0064 §11: una actividad por turno, hija de la traza de quien lo pidió; lo que llama adentro (el proveedor, la base) cuelga de ella.
        using var activity = AssistantTracing.StartTurn(candidate.TurnId, candidate.TraceParent);
        var lease = candidate.LeaseId ?? Guid.NewGuid();
        // Un turno de un motor más nuevo no se arma con este: solo se cierra, vencido y sin llamar al proveedor (0064 §6, B12).
        if (!candidate.KnownEngine) { await RecoverAsync(candidate, lease, activity); return; }
        await using var scope = scopes.CreateAsyncScope();
        var actors = scope.ServiceProvider.GetRequiredService<IExecutionActorFactory>();
        var prepared = await actors.RevalidateAsync(candidate.Actor, hostToken);
        if (prepared.IsFailure) { await RecoverAsync(candidate, lease, activity); return; }
        using var actor = scope.ServiceProvider.GetRequiredService<IExecutionActorScope>().Enter(prepared.Value);
        // Las fuentes y sus relecturas heredan el idioma de la cuenta solo en el flujo async del turno.
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(prepared.Value.Culture);
        var service = scope.ServiceProvider.GetRequiredService<IAssistantTurnService>();
        var claimed = await service.ClaimAsync(candidate.TurnId, lease, hostToken);
        if (claimed.IsFailure)
        {
            if (claimed.Error.Code != AssistantErrors.TurnInProgress.Code) await RecoverAsync(candidate, lease, activity);
            return;
        }

        var turn = claimed.Value;
        if (turn.RecoverOnly)
        {
            using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
            AssistantTracing.MarkOutcome(activity, "Failed", AssistantErrors.ProviderUnavailable.Code);
            await service.CompleteAsync(turn.TurnId, lease, "Failed", AssistantErrors.ProviderUnavailable.Code, finish.Token);
            return;
        }

        var run = new TurnRun(scope.ServiceProvider, service, candidate, turn, lease);
        if (turn.PendingScreenContext is not null || turn.PendingChoice is not null)
        {
            if (await PreloadContextAsync(run, activity, hostToken) is not { } withContext) return;
            run = run with { Turn = withContext };
        }

        await CloseAsync(run, await RunTurnAsync(run, hostToken), activity);
    }

    /// <summary>Ejecuta la consulta elegida por el carril normal, con sus sujetos y permisos vivos hasta entregar.</summary>
    private static async Task<Result<IReadOnlyList<ChatMessage>>> PreloadChoiceAsync(TurnRun run,
        AssistantSelectedQuery choice, CancellationToken ct)
    {
        var result = await run.Service.ExecuteToolAsync(run.Turn.TurnId, run.Lease, choice.Key, choice.Arguments, ct);
        if (result.IsFailure) return result.Error;
        if (result.Value.QueryKey != choice.Query || result.Value.Choices is not null ||
            result.Value.Requirement?.CompanyIds is not { Count: 1 } scope || !scope.Contains(choice.CompanyId))
            return AssistantErrors.QuickQueryNotAvailable;
        const string callId = "company_choice";
        return Result.Success<IReadOnlyList<ChatMessage>>([
            new(ChatRole.Assistant, [new FunctionCallContent(callId, choice.Key, choice.Arguments.Deserialize<Dictionary<string, object?>>())]),
            new(ChatRole.Tool, [new FunctionResultContent(callId, result.Value.Data)]),
        ]);
    }

    /// <summary>
    /// Suma al pedido la lectura elegida o lo que muestra la pantalla; null si el turno ya no sigue. Si la relectura se rompe, lo cierra con su error: antes
    /// quedaba tomado y la respuesta, colgada hasta que vencía.
    /// </summary>
    private async Task<AssistantTurnExecution?> PreloadContextAsync(TurnRun run,
        System.Diagnostics.Activity? activity, CancellationToken hostToken)
    {
        try
        {
            var preloaded = run.Turn.PendingChoice is { } choice
                ? await PreloadChoiceAsync(run, choice, hostToken)
                : await run.Service.PreloadScreenContextAsync(run.Turn.TurnId, run.Lease, run.Turn.PendingScreenContext!,
                    added => LeavesRoom(run, added), hostToken);
            if (preloaded.IsSuccess) return run.Turn.WithPreload(preloaded.Value);
            if (preloaded.Error.Code != AssistantErrors.TurnInProgress.Code)
            {
                await RecoverAsync(run.Candidate, run.Lease, activity);
                return null;
            }
        }
        catch (Exception exception) when (!hostToken.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, "AssistantTurn", exception);
        }

        // Detener puede llegar antes de que arranque el monitor. El cierre verifica la reserva y respeta la detención.
        var outcome = new TurnOutcome();
        outcome.Interrupt();
        await CloseAsync(run, outcome, activity);
        return null;
    }

    private Task CloseAsync(TurnRun run, TurnOutcome outcome, System.Diagnostics.Activity? activity)
    {
        AssistantTracing.MarkOutcome(activity, outcome.Terminal, outcome.Code);
        return FinalizeAsync(run, outcome, activity);
    }

    /// <summary>
    /// Corre el turno con su plazo y el monitor que lo corta, y devuelve cómo terminó. El plazo del turno, el apagado o la persona
    /// cortan con el token de quien llama: no es una respuesta del proveedor. AssistantChatClient entrega cada falla del proveedor
    /// con su estado HTTP o su transporte, sin el cuerpo (0064 §7).
    /// </summary>
    private async Task<TurnOutcome> RunTurnAsync(TurnRun run, CancellationToken hostToken)
    {
        using var deadline = CreateDeadline(run.Turn.DeadlineAtUtc, clock);
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(hostToken, deadline.Token);
        Task monitor;
        using (ExecutionContext.SuppressFlow()) monitor = Task.Run(() => MonitorAsync(run.Candidate, run.Lease, execution), CancellationToken.None);
        var outcome = new TurnOutcome();
        try
        {
            var next = await RunModelAsync(run, outcome, execution);
            if (next is not null) await RunModelAsync(run with { Turn = next }, outcome, execution);
        }
        catch (OperationCanceledException) { outcome.Interrupt(); }
        catch (HttpRequestException failure) { outcome.FailByProvider(AssistantProviderFailureClassifier.Classify(failure)); }
        catch (Exception exception) { outcome.Interrupt(); ExceptionLog.Write(logger, "AssistantTurn", exception); }
        finally
        {
            execution.Cancel();
            try { await monitor; } catch (OperationCanceledException) { }
        }

        return outcome;
    }

    private async Task<AssistantTurnExecution?> RunModelAsync(TurnRun run, TurnOutcome outcome, CancellationTokenSource execution)
    {
        outcome.SettingsVersion = await SettingsVersionAsync(run.Services, run.Turn.Binding.Mode, execution.Token);
        // El actor, el checkpoint y su reserva ya están confirmados cuando la fábrica prepara la clave y el modelo.
        run.Services.GetRequiredService<IAssistantChatContext>().Binding = run.Turn.Binding;
        var clientResult = await run.Services.GetRequiredService<IChatClientFactory>().CreateAsync(execution.Token);
        if (clientResult.IsFailure)
        {
            outcome.Fail(clientResult.Error.Code);
            return null;
        }
        using var client = clientResult.Value;
        return await RunCallsAsync(run, client, outcome, execution);
    }

    /// <summary>Los pasos del turno, de a una llamada al proveedor y sus herramientas, hasta la respuesta final o un corte.</summary>
    internal async Task<AssistantTurnExecution?> RunCallsAsync(TurnRun run, IChatClient client, TurnOutcome outcome, CancellationTokenSource execution)
    {
        var (service, turn, lease) = (run.Service, run.Turn, run.Lease);
        var messages = turn.Messages.ToList();
        var emittedText = turn.StartCallSequence > 1;
        var forwardedAuthoring = new HashSet<string>(turn.DocumentAuthoringPermissions ?? [], StringComparer.Ordinal);
        for (var sequence = turn.StartCallSequence; sequence <= AssistantTechnicalLimits.MaxCallsPerTurn; sequence++)
        {
            var authorized = await service.CheckExecutionAsync(turn.TurnId, lease, execution.Token);
            if (authorized.IsFailure) { outcome.Fail(authorized.Error.Code); return null; }
            if (!authorized.Value) { outcome.Stop(); return null; }
            if (await AuthoringForwardingFailureAsync(run, forwardedAuthoring, execution.Token) is { } blocked)
            { outcome.Fail(blocked); return null; }
            if (!AssistantTurnContextGuard.Fits(messages, turn.Tools, turn.Binding)) { outcome.Fail(AssistantErrors.ProviderContextTooLarge.Code); return null; }
            var begun = await service.BeginCallAsync(turn.TurnId, lease, sequence, execution.Token);
            if (begun.IsFailure) { outcome.Fail(begun.Error.Code); return null; }
            outcome.InFlight = true;
            var (updates, counts, pendingDelta) = await StreamWithRetryAsync(run, client, messages, outcome, execution,
                () => emittedText, () => emittedText = true, forwardedAuthoring);
            // Cortado justo al terminar el stream (el plazo o el apagado): el paso salió y se cobra, así que es incierto. Lo que ya
            // llegó (el final del texto y el uso del cierre, que viene sin texto) se guarda antes, con un plazo propio: si no, el paso
            // quedaría cobrado con el uso de su inicio y sin el final de su texto (KAN-75). Si el turno ya no admite el checkpoint
            // (se detuvo, perdió el lease o el permiso), lo decide el servicio.
            if (execution.IsCancellationRequested)
            {
                if (!outcome.IsComplete) return null;
                if (pendingDelta is not null || counts is not null)
                {
                    using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
                    await service.CheckpointAsync(turn.TurnId, lease, pendingDelta, counts, true, finish.Token);
                }

                outcome.Interrupt();
                return null;
            }

            var ended = await service.CheckpointAsync(turn.TurnId, lease, pendingDelta, counts, true, execution.Token);
            if (ended.IsFailure) { outcome.Refuse(ended.Error.Code, counts); return null; }
            outcome.InFlight = false;
            if (!outcome.IsComplete) return null;
            var response = updates.ToChatResponse();
            var calls = response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>().ToList();
            if (calls.Count == 0)
            {
                await GenerateTitleAsync(run.Services, service, turn, lease, execution.Token);
                return null;
            }

            if (sequence == AssistantTechnicalLimits.MaxCallsPerTurn || calls.Count > AssistantTechnicalLimits.MaxToolCallsPerStep)
            { outcome.Fail(AssistantErrors.ProviderUnavailable.Code); return null; }
            if (calls.Any(call => call.Name == AssistantHomeAuthoringTool.Name))
                return await StartHomeAuthoringAsync(run, sequence, calls, outcome, execution.Token);
            messages.AddMessages(response);
            var discovered = new HashSet<string>(StringComparer.Ordinal);
            if (await RunToolsAsync(run, messages, calls, sequence + 1, outcome, discovered, execution.Token) is not { } results) return null;
            foreach (var call in calls)
                if (turn.OfferedAuthoring?.Contains(call.Name) == true) forwardedAuthoring.Add(call.Name);
            messages.Add(results);
            var live = await service.RefreshToolsAsync(turn, execution.Token);
            if (live.IsFailure) { outcome.Fail(live.Error.Code); return null; }
            ReplacePreloads(turn, live.Value, messages);
            turn = Expand(live.Value, messages, discovered);
            run = run with { Turn = turn };
        }
        return null;
    }

    private static async Task<AssistantTurnExecution?> StartHomeAuthoringAsync(TurnRun run, int sequence,
        List<FunctionCallContent> calls, TurnOutcome outcome, CancellationToken ct)
    {
        if (calls.Count != 1 || !run.Turn.Tools.Any(tool => tool.Name == AssistantHomeAuthoringTool.Name)
            || AssistantHomeAuthoringTool.ReadKind(JsonSerializer.SerializeToElement(calls[0].Arguments)) is not { } kind)
        {
            outcome.Fail(AssistantErrors.QuickQueryNotAvailable.Code);
            return null;
        }
        var selected = await run.Service.StartHomeAuthoringAsync(run.Turn.TurnId, run.Lease, sequence, kind, ct);
        if (selected.IsFailure)
        {
            outcome.Fail(selected.Error.Code);
            return null;
        }
        var next = await run.Service.ClaimAsync(run.Turn.TurnId, run.Lease, ct);
        if (next.IsFailure || next.Value.RecoverOnly || next.Value.StartCallSequence != sequence + 1)
        {
            outcome.Fail(next.IsFailure ? next.Error.Code : AssistantErrors.TurnInProgress.Code);
            return null;
        }
        return next.Value;
    }

    internal async Task<(List<ChatResponseUpdate> Updates, AssistantCallUsage? Counts, string? PendingDelta)> StreamWithRetryAsync(
        TurnRun run, IChatClient client, List<ChatMessage> messages, TurnOutcome outcome, CancellationTokenSource execution,
        Func<bool> hasEmittedText, Action markEmittedText, IReadOnlySet<string>? forwardedAuthoring = null)
    {
        var retries = 0;
        while (true)
        {
            if (forwardedAuthoring is not null &&
                await AuthoringForwardingFailureAsync(run, forwardedAuthoring, execution.Token) is { } blocked)
            {
                outcome.Fail(blocked);
                return ([], NothingSent, null);
            }
            // Un intento que ya recibió algo del proveedor (texto, razonamiento o uso) no se repite: pudo cobrarse (KAN-120).
            var received = false;
            try
            {
                return await StreamAsync(run, client, messages, outcome, execution, () => received = true, markEmittedText);
            }
            catch (HttpRequestException failure) when (!execution.IsCancellationRequested && !received
                && AssistantProviderFailureClassifier.TryGetRetryDelay(failure, retries, hasEmittedText(),
                    run.Turn.DeadlineAtUtc - clock.GetUtcNow().UtcDateTime, out var delay))
            {
                retries++;
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay, clock, execution.Token);
                // Antes de volver a mandar el contexto, el turno sigue autorizado y con este lease, como antes de cada llamada:
                // si se detuvo, perdió el lease o la persona ya no puede, queda el 429 de este intento, sin reenviar nada.
                var authorized = await run.Service.CheckExecutionAsync(run.Turn.TurnId, run.Lease, execution.Token);
                if (authorized.IsFailure || !authorized.Value) throw;
                var current = await run.Service.RefreshToolsAsync(run.Turn, execution.Token);
                if (current.IsFailure || !current.Value.RetainsOfferOf(run.Turn)) throw;
            }
        }
    }

    private static async Task<string?> AuthoringForwardingFailureAsync(TurnRun run, IReadOnlySet<string> keys, CancellationToken ct)
    {
        if (keys.Count == 0) return null;
        var allowed = await run.Service.CanForwardAuthoringAsync(run.Turn.TurnId, run.Lease, keys, ct);
        if (allowed.IsFailure) return allowed.Error.Code;
        return allowed.Value ? null : AssistantErrors.QuickQueryNotAvailable.Code;
    }

    /// <summary>
    /// Una llamada al proveedor, en stream: acumula los fragmentos en memoria y persiste checkpoints acotados por
    /// intervalo o tamaño (el primer texto sale enseguida), devolviendo el resto pendiente para cerrarlo junto con el
    /// fin del paso; si un checkpoint falla, el turno queda fallado y se corta. SDK-only context: retain every content
    /// block and let the official assembler merge streamed reasoning/signature fragments. Only TextContent reaches
    /// durable storage.
    /// </summary>
    private async Task<(List<ChatResponseUpdate> Updates, AssistantCallUsage? Counts, string? PendingDelta)> StreamAsync(
        TurnRun run, IChatClient client, List<ChatMessage> messages, TurnOutcome outcome, CancellationTokenSource execution,
        Action markReceived, Action markEmittedText)
    {
        var updates = new List<ChatResponseUpdate>();
        var pending = new StringBuilder();
        AssistantCallUsage? counts = null;
        var flushedFirstText = false;
        var lastCheckpointAt = 0L;
        await foreach (var update in client.GetStreamingResponseAsync(messages,
            new ChatOptions { Tools = run.Turn.Tools.ToList(), MaxOutputTokens = run.Turn.MaxOutputTokens }, execution.Token))
        {
            var text = string.Concat(update.Contents.OfType<TextContent>().Select(content => content.Text));
            updates.Add(update);
            markReceived();
            // El cliente no envía cache_control, así que no hay escrituras de caché (0, 0, 0) y el desglose está completo (KAN-73).
            foreach (var usage in update.Contents.OfType<UsageContent>())
                counts = new AssistantCallUsage(usage.Details.InputTokenCount ?? counts?.InputTokens,
                    usage.Details.OutputTokenCount ?? counts?.OutputTokens,
                    usage.Details.CachedInputTokenCount ?? counts?.CacheReadTokens ?? 0,
                    0, 0, 0, usage.Details.ReasoningTokenCount ?? counts?.ReasoningTokens, true);
            if (text.Length == 0) continue;
            markEmittedText();
            pending.Append(text);
            if (flushedFirstText && pending.Length < CheckpointMaxCharacters && clock.GetElapsedTime(lastCheckpointAt) < CheckpointInterval)
                continue;
            var checkpoint = await run.Service.CheckpointAsync(run.Turn.TurnId, run.Lease, pending.ToString(), counts, false, execution.Token);
            if (checkpoint.IsFailure) { outcome.Refuse(checkpoint.Error.Code, counts); execution.Cancel(); break; }
            pending.Clear();
            flushedFirstText = true;
            lastCheckpointAt = clock.GetTimestamp();
        }

        return (updates, counts, pending.Length > 0 ? pending.ToString() : null);
    }

    /// <summary>
    /// Cierra el turno con un plazo propio, independiente del navegador y del proveedor. Sin conexión no salió nada: la llamada
    /// marcada no se cobra (0064 §7). Cerrado, anota para quien paga lo que respondió el proveedor, si leyó su configuración.
    /// </summary>
    private async Task FinalizeAsync(TurnRun run, TurnOutcome outcome, System.Diagnostics.Activity? activity)
    {
        using var finalization = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        try
        {
            if ((outcome.ProviderFailure == AssistantErrors.ProviderUnavailableCode ? NothingSent : outcome.UnsavedUsage) is { } usage)
                await run.Service.CheckpointAsync(run.Turn.TurnId, run.Lease, null, usage, true, finalization.Token);
            var closed = await run.Service.CompleteAsync(run.Turn.TurnId, run.Lease, outcome.Terminal, outcome.Code, finalization.Token);
            if (closed.IsFailure) await RecoverAsync(run.Candidate, run.Lease, activity);
            else if (outcome.SettingsVersion is { } version && (outcome.IsComplete || outcome.ProviderFailure is not null))
                await RecordProviderOutcomeAsync(run.Services, run.Turn.Binding.Mode, outcome.IsComplete ? null : outcome.ProviderFailure,
                    version, finalization.Token);
        }
        catch (Exception exception) { ExceptionLog.Write(logger, "AssistantTurn", exception); }
    }

    /// <summary>Lo que el turno usa mientras corre, del scope del actor que lo reclamó.</summary>
    internal sealed record TurnRun(IServiceProvider Services, IAssistantTurnService Service, AssistantTurnDiscovery Candidate,
        AssistantTurnExecution Turn, Guid Lease);

    /// <summary>
    /// Cómo termina un turno: el estado y el código con que se cierra; la falla que dijo el proveedor, aparte de las demás,
    /// porque solo esa se anota para quien paga (0064 §7); si un paso reservado no terminó, que pudo llegar al proveedor y se
    /// cobra (0064 §1), y la versión de la configuración de quien paga leída antes de armar el cliente: si alguien la guarda
    /// mientras el turno espera, lo que responda el proveedor es de la clave de antes y no se anota sobre la nueva (B13).
    /// </summary>
    internal sealed class TurnOutcome
    {
        internal string Terminal { get; private set; } = "Complete";
        internal string? Code { get; private set; }
        internal string? ProviderFailure { get; private set; }
        internal bool InFlight { get; set; }
        internal uint? SettingsVersion { get; set; }
        internal bool IsComplete => Terminal == "Complete";
        /// <summary>
        /// El uso de un paso cuyo texto no se guardó porque a quien pregunta le quitaron el permiso. El paso salió: se cobra por lo que
        /// usó, no por lo máximo que se había reservado.
        /// </summary>
        internal AssistantCallUsage? UnsavedUsage { get; private set; }
        internal void Fail(string code) => (Terminal, Code) = ("Failed", code);
        /// <summary>El turno no admitió lo que se iba a guardar.</summary>
        internal void Refuse(string code, AssistantCallUsage? counts)
        {
            Fail(code);
            if (code == AssistantErrors.TurnAccessRevokedCode) UnsavedUsage = counts;
        }
        internal void Stop() => Terminal = "Stopped";
        internal void FailByProvider(string code) { Fail(code); ProviderFailure = code; }
        /// <summary>Cortado: incierto si un paso reservado pudo llegar al proveedor; si no, no disponible.</summary>
        internal void Interrupt() => Fail(InFlight ? AssistantErrors.ProviderUncertainCode : AssistantErrors.ProviderUnavailable.Code);
    }

    private static readonly AssistantCallUsage NothingSent = new(0, 0, 0, 0, 0, 0, 0, true);

    /// <summary>Si no se puede leer, el turno sigue igual (una falla pasajera de la base no lo cancela) y su resultado no se anota.</summary>
    private async Task<uint?> SettingsVersionAsync(IServiceProvider services, AssistantMode funding, CancellationToken ct)
    {
        try
        {
            var read = await services.GetRequiredService<IAssistantSettingsService>().GetSettingsVersionAsync(funding, ct);
            return read.IsSuccess ? read.Value : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException) { ExceptionLog.Write(logger, "AssistantProviderOutcome", exception); return null; }
    }

    /// <summary>
    /// Fuera del turno, que ya quedó cerrado: la falla queda anotada para quien paga, o se limpia si respondió, sin cambiar la
    /// versión de su configuración. Si no se puede escribir, el turno no cambia.
    /// </summary>
    private async Task RecordProviderOutcomeAsync(IServiceProvider services, AssistantMode funding, string? failure, uint settingsVersion, CancellationToken ct)
    {
        try
        {
            var recorded = await services.GetRequiredService<IAssistantSettingsService>().RecordProviderOutcomeAsync(funding, failure, settingsVersion, ct);
            if (recorded.IsFailure) LogFailure(logger, recorded.Error.Code);
        }
        catch (Exception exception) { ExceptionLog.Write(logger, "AssistantProviderOutcome", exception); }
    }

    private async Task MonitorAsync(AssistantTurnDiscovery candidate, Guid lease, CancellationTokenSource execution)
    {
        var renewedAt = clock.GetTimestamp();
        try
        {
            await using var subscription = notifier is null
                ? null
                : await notifier.SubscribeStopAsync(candidate.TurnId, execution.Token);
            while (!execution.IsCancellationRequested)
            {
                var wait = options.Value.LeaseHeartbeatInterval - clock.GetElapsedTime(renewedAt);
                if (wait > TimeSpan.Zero)
                {
                    if (subscription is not null) await subscription.WaitAsync(wait, execution.Token);
                    else await Task.Delay(wait, clock, execution.Token);
                }
                await using var scope = scopes.CreateAsyncScope();
                var actor = await scope.ServiceProvider.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(candidate.Actor, execution.Token);
                if (actor.IsFailure) { execution.Cancel(); break; }
                using var entered = scope.ServiceProvider.GetRequiredService<IExecutionActorScope>().Enter(actor.Value);
                // El monitor arranca con SuppressFlow y revalida al actor por su cuenta.
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(actor.Value.Culture);
                var service = scope.ServiceProvider.GetRequiredService<IAssistantTurnService>();
                if (clock.GetElapsedTime(renewedAt) < options.Value.LeaseHeartbeatInterval)
                {
                    // La señal de Detener sólo despierta. El estado confirmado decide si se cancela.
                    var checkedTurn = await service.CheckExecutionAsync(candidate.TurnId, lease, execution.Token);
                    if (checkedTurn.IsFailure || !checkedTurn.Value) { execution.Cancel(); break; }
                    continue;
                }
                // La renovación valida identidad, autorización, privacidad, plazo, Detener y la reserva bajo lock.
                var renewed = await service.HeartbeatAsync(candidate.TurnId, lease, execution.Token);
                if (renewed.IsFailure) { execution.Cancel(); break; }
                renewedAt = clock.GetTimestamp();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception exception) { ExceptionLog.Write(logger, "AssistantTurn", exception); execution.Cancel(); }
    }

    private static async Task GenerateTitleAsync(IServiceProvider services, IAssistantTurnService service,
        AssistantTurnExecution turn, Guid lease, CancellationToken ct)
    {
        var admitted = await service.BeginTitleAsync(turn.TurnId, lease, ct);
        if (admitted.IsFailure || admitted.Value is not { } titleCall) return;
        string? title = null;
        AssistantCallUsage? usage = null;
        try
        {
            services.GetRequiredService<IAssistantChatContext>().Binding = titleCall.Binding;
            var provided = await services.GetRequiredService<IChatClientFactory>().CreateAsync(ct);
            if (provided.IsSuccess)
            {
                using var client = provided.Value;
                if (AssistantTurnContextGuard.Fits(titleCall.Messages, [], titleCall.Binding))
                {
                    var response = await client.GetResponseAsync(titleCall.Messages,
                        new ChatOptions { MaxOutputTokens = AssistantTechnicalLimits.TitleMaxOutputTokens }, ct);
                    title = response.Text;
                    if (response.Usage is { } counts)
                        usage = new AssistantCallUsage(counts.InputTokenCount, counts.OutputTokenCount, counts.CachedInputTokenCount ?? 0,
                            0, 0, 0, counts.ReasoningTokenCount, true);
                }
                else usage = new AssistantCallUsage(0, 0, 0, 0, 0, 0, 0, true);
            }
            else usage = new AssistantCallUsage(0, 0, 0, 0, 0, 0, 0, true);
        }
        catch (Exception) when (!ct.IsCancellationRequested) { /* The admitted call remains conservatively billable. */ }
        await service.FinishTitleAsync(turn.TurnId, lease, titleCall.ConversationVersion, title, usage, ct);
        services.GetRequiredService<IAssistantChatContext>().Binding = turn.Binding;
    }

    private async Task RecoverAsync(AssistantTurnDiscovery candidate, Guid lease, System.Diagnostics.Activity? activity)
    {
        // Se cierra sin completarse: en la traza es un error.
        AssistantTracing.MarkOutcome(activity, "Failed", null);
        // Trusted technical closure uses original scope only; no actor, chat, or provider is resolved here.
        using var timeout = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        await using var scope = scopes.CreateAsyncScope();
        async Task Recover(IServiceProvider provider, CancellationToken ct)
        {
            var result = await provider.GetRequiredService<IAssistantTurnService>().RecoverAsync(candidate.TurnId, lease, ct);
            if (result.IsFailure) LogFailure(logger, result.Error.Code);
        }

        if (candidate.Actor.TenantId is { } tenantId)
            await scope.ServiceProvider.GetRequiredService<TenantJobRunner>().RunAsync([tenantId], Recover, timeout.Token);
        else await Recover(scope.ServiceProvider, timeout.Token);
    }

    internal static CancellationTokenSource CreateDeadline(DateTime deadlineAtUtc, TimeProvider clock)
    {
        var remaining = deadlineAtUtc - clock.GetUtcNow().UtcDateTime;
        if (remaining > TimeSpan.Zero) return new CancellationTokenSource(remaining, clock);
        var expired = new CancellationTokenSource();
        expired.Cancel();
        return expired;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Assistant turn runner failed: {Failure}")]
    private static partial void LogFailure(ILogger logger, string failure);
}

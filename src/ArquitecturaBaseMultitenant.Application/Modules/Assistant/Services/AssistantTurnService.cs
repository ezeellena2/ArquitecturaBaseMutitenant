using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Los pasos de un turno del Asistente con su transacción: tomarlo y armar lo que va al modelo, cada llamada, cada herramienta, la pantalla
/// releída y el cierre. Lo que lee una herramienta corre en un alcance de solo lectura y descartado, y recién después se anota.
/// </summary>
internal sealed class AssistantTurnService(AssistantTurnWriter writer, AssistantTurnBuilder builder, AssistantTurnToolBuilder tools,
    IAssistantTurnNotifier notifier, AssistantRequestTimeBuilder requestTime, ICapabilityReadOnlyScope readOnly,
    AssistantToolResultWriter results, AssistantTurnSignalIssuer signals, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<AssistantTurnService> logger) : IAssistantTurnService
{
    public Task<Result<AssistantTurnExecution>> ClaimAsync(Guid id, Guid lease, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantTurnExecution>(logger, clock, "AssistantTurnClaim", async () =>
        {
            var result = await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                var claimed = await writer.ClaimAsync(id, lease, c);
                if (claimed.IsSuccess) await signals.ScheduleGuardAsync(id, c);
                return claimed;
            }, CommitPolicy.OnSuccess, ct);
            if (result.IsFailure || !result.Value.NeedsPreparation) return result;
            var messages = result.Value.Messages.ToList();
            var context = result.Value.ContextMessages ?? [];
            var asked = -1;
            for (var index = 0; index < context.Count; index++) if (context[index].Role == AssistantMessageRole.User) asked = index;
            var formAuthoring = result.Value.OfferedAuthoring?.Contains(AssistantAuthoringTools.ProposeForm) == true;
            StructuredAuthoringExampleOffer? exampleOffer = null;
            for (var index = 0; index < context.Count; index++)
            {
                if (context[index].Attachments.Count == 0 || formAuthoring && index != asked) continue;
                if (formAuthoring)
                {
                    var includeTemplates = result.Value.OfferedAuthoring?.Contains(AssistantAuthoringTools.ReadForms) == true;
                    var example = await tools.PrepareExampleAsync(result.Value.ConversationId, context[index], includeTemplates, ct);
                    if (example.IsFailure) return example.Error;
                    if (example.Value is { } prepared)
                    {
                        AssistantHomeDocumentPrompt.Add(messages[index + 1], messages[0], prepared, result.Value.Requester?.Culture);
                        exampleOffer = new(prepared.File.Id, [.. prepared.Prepared.Templates.Select(template => template.Id)]);
                        continue;
                    }
                }
                var binaryIds = context[index].Attachments.Where(row => !AssistantTurnAuthoringResolver.NeedsPreparation(row.MediaType))
                    .Select(row => row.Id).ToArray();
                if (binaryIds.Length > 0)
                {
                    var content = await tools.ReadAttachmentsAsync(result.Value.ConversationId, binaryIds, ct);
                    if (content.IsFailure) return content.Error;
                    foreach (var file in content.Value)
                        if (!AssistantTurnAuthoringResolver.NeedsPreparation(file.MediaType))
                            messages[index + 1].Contents.Add(new Microsoft.Extensions.AI.DataContent(file.Bytes, file.MediaType));
                }
                if (index == asked && result.Value.OfferedAuthoring?.Contains(AssistantAuthoringTools.ProposeCatalog) == true)
                {
                    var spreadsheet = await tools.ReadSpreadsheetAsync(result.Value.ConversationId, context[index], ct);
                    if (spreadsheet.IsFailure) return spreadsheet.Error;
                    if (spreadsheet.Value is { } prepared)
                        messages[index + 1].Contents.Add(new Microsoft.Extensions.AI.TextContent(
                            AssistantProviderJson.Serialize(new { kind = "spreadsheet", sample = prepared.Sample })));
                }
            }
            if (asked >= 0 && result.Value.StartCallSequence > 1
                && result.Value.OfferedAuthoring?.Contains(AssistantAuthoringTools.ProposeCatalog) == true)
            {
                var source = await builder.AuthoringSpreadsheetAsync(id, ct);
                if (source.IsFailure) return source.Error;
                if (source.Value is { } original)
                {
                    var spreadsheet = await tools.ReadSpreadsheetAsync(result.Value.ConversationId, original.AttachmentId, ct);
                    if (spreadsheet.IsFailure) return spreadsheet.Error;
                    if (spreadsheet.Value is { } prepared)
                        messages[asked + 1].Contents.Add(new Microsoft.Extensions.AI.TextContent(
                            AssistantProviderJson.Serialize(new { kind = "spreadsheet", sample = prepared.Sample })));
                }
            }
            // 0068 §7: el mensaje con una propuesta lleva la acción y lo que escribió el modelo, nunca lo resuelto ni los nombres.
            // La conversación entra entera (o el turno falla con ContextTooLarge), así la última propuesta nunca queda afuera.
            var written = await builder.ProposalHistoryAsync(result.Value.ConversationId, context.Select(row => row.Id).ToArray(), ct);
            for (var index = 0; index < context.Count; index++)
                if (written.TryGetValue(context[index].Id, out var proposal))
                    messages[index + 1].Contents.Add(new Microsoft.Extensions.AI.TextContent(proposal));
            // 0064 §9: la hora del pedido y la zona del perfil, al final del último mensaje de la persona, como el canal (0054 §1).
            if (asked >= 0 && result.Value.Requester is { } requester)
                messages[asked + 1].Contents.Add(new Microsoft.Extensions.AI.TextContent(
                    await requestTime.BuildAsync(context[asked].CreatedAtUtc, requester, ct)));
            var withTools = await PrepareToolsAsync(result.Value, messages, context, asked, ct);
            return withTools with
            {
                DocumentAuthoringExample = exampleOffer,
                DocumentAuthoringPermissions = exampleOffer?.TemplateIds.Count switch
                {
                    null => null,
                    0 => [AssistantAuthoringTools.ProposeForm],
                    _ => [AssistantAuthoringTools.ProposeForm, AssistantAuthoringTools.ReadForms],
                },
            };
        });

    private async Task<AssistantTurnExecution> PrepareToolsAsync(AssistantTurnExecution turn, List<ChatMessage> messages,
        IReadOnlyList<AssistantMessageResponse> context, int asked, CancellationToken ct)
    {
        var handoffAuthoringOnly = turn.StartCallSequence > 1;
        var (prepared, datasets) = await BuildOfferAsync(turn, ct);
        var previous = asked - 1;
        while (previous >= 0 && context[previous].Role != AssistantMessageRole.User) previous--;
        var reply = previous >= 0 && previous + 1 < asked && context[previous + 1] is
        { Role: AssistantMessageRole.Assistant, Status: AssistantMessageStatus.Complete } message ? message : null;
        var selected = handoffAuthoringOnly || asked < 0 ? prepared.Tools : tools.Select(prepared.Tools, context[asked],
            previous < 0 ? null : context[previous], reply, turn.CanContinueAuthoring, datasets, prepared.Offer!.Actions);
        foreach (var tool in selected)
            if (prepared.ToolContext.TryGetValue(tool.Name, out var extra)) messages.AddRange(extra);
        return prepared with
        {
            Tools = selected,
            DeferredTools = prepared.Tools.Except(selected).ToArray(),
            Messages = messages,
            ContextMessages = null,
            PendingScreenContext = PendingScreenContextOf(handoffAuthoringOnly, context, asked),
        };
    }

    public Task<Result<AssistantTurnExecution>> RefreshToolsAsync(AssistantTurnExecution turn, CancellationToken ct) =>
        OperationLog.RunQuietAsync<AssistantTurnExecution>(logger, clock, "AssistantTurnRefreshTools", async () =>
        {
            if (turn.Offer is null) return turn;
            var (current, _) = await BuildOfferAsync(turn, ct);
            var active = turn.Tools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
            var pending = turn.DeferredTools.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
            return current with
            {
                Tools = current.Tools.Where(tool => active.Contains(tool.Name)).ToArray(),
                DeferredTools = current.Tools.Where(tool => pending.Contains(tool.Name)).ToArray(),
            };
        });

    private async Task<(AssistantTurnExecution Turn, AssistantReportToolData? Datasets)> BuildOfferAsync(
        AssistantTurnExecution claimed, CancellationToken ct)
    {
        var handoffAuthoringOnly = claimed.StartCallSequence > 1;
        var preload = new Dictionary<string, ChatMessage[]>(StringComparer.Ordinal);
        // 0068 §7: la lista precargada de lo sellado que se sigue ofreciendo, al final del pedido y como resultado de una
        // herramienta: es un dato, nunca una instrucción. Sin nada que ofrecer, el turno va sin las herramientas de acciones.
        AssistantToolExecution? preloaded = null;
        if (claimed.OfferedActions is { Count: > 0 } offered)
            preloaded = await readOnly.RunAsync<AssistantTurnToolBuilder, AssistantToolExecution?>((inner, c) =>
                inner.PreloadActionsAsync(new(offered, claimed.Binding.ProviderModelId, false), c), ct);
        if (preloaded is not null)
        {
            preload[AssistantActionTools.ListKey] = Pair(AssistantActionTools.PreloadCallId, AssistantActionTools.ListKey, preloaded.Data);
        }
        // ADR 0074, pilar 2: los datasets que quien pregunta puede usar, también como dato y al final; sin ninguno, va sin report.
        var datasets = handoffAuthoringOnly ? null
            : await readOnly.RunAsync<AssistantTurnToolBuilder, AssistantReportToolData?>((inner, c) => inner.PreloadReportsAsync(c, claimed.Offer), ct);
        if (datasets is not null)
        {
            preload[AssistantReportBuilder.ToolKey] = Pair(AssistantReportBuilder.PreloadCallId, AssistantReportBuilder.PreloadKey,
                AssistantProviderJson.Serialize(datasets));
        }
        var topics = new HashSet<string>(StringComparer.Ordinal);
        var declarations = await readOnly.RunAsync<AssistantTurnToolBuilder, IReadOnlyList<AITool>>((inner, c) =>
            inner.BuildAsync(preloaded is not null, datasets is not null, c, claimed.OfferedAuthoring,
                claimed.OfferedHomeHandoff, claimed.CanContinueAuthoring, handoffAuthoringOnly, topics, claimed.Offer), ct);
        var offer = new AssistantToolOffer(declarations.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal), topics,
            (datasets?.Datasets ?? []).Select(row => row.Dataset).ToHashSet(StringComparer.Ordinal),
            preloaded?.Action?.Offered ?? System.Collections.ObjectModel.ReadOnlySet<string>.Empty);
        if (claimed.Offer is { Screen: { } key } previous && claimed.ToolContext.TryGetValue(key, out var screen)
            && await readOnly.RunAsync<AssistantScreenContextResolver, bool>(
                (resolver, c) => resolver.CanReuseAsync(key, previous.Topics, topics, c), ct))
        {
            preload[key] = screen;
            offer = offer with { Screen = key };
        }
        return (claimed with { Tools = declarations, ToolContext = preload, Offer = offer, OfferedActions = [.. offer.Actions] }, datasets);

        static ChatMessage[] Pair(string id, string key, string data) =>
        [
            new(ChatRole.Assistant, [new FunctionCallContent(id, key)]),
            new(ChatRole.Tool, [new FunctionResultContent(id, data)]),
        ];
    }

    private static AssistantMessageContextResponse? PendingScreenContextOf(
        bool handoffAuthoringOnly, IReadOnlyList<AssistantMessageResponse> context, int asked) =>
        !handoffAuthoringOnly && asked >= 0 ? context[asked].Context : null;
    public Task<Result> StartHomeAuthoringAsync(Guid id, Guid lease, int sequence, AssistantHomeAuthoringKind kind, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantStartHomeAuthoring", () => unitOfWork.ExecuteInTransactionAsync(
            c => writer.StartHomeAuthoringAsync(id, lease, sequence, kind, c), CommitPolicy.OnSuccess, ct));

    public Task<Result> BeginCallAsync(Guid id, Guid lease, int sequence, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnBeginCall", () => unitOfWork.ExecuteInTransactionAsync(c => writer.BeginCallAsync(id, lease, sequence, c), CommitPolicy.OnSuccess, ct));
    public Task<Result<AssistantTitleCall?>> BeginTitleAsync(Guid id, Guid lease, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantTitleCall?>(logger, clock, "AssistantTurnBeginTitle", () => unitOfWork.ExecuteInTransactionAsync(c => writer.BeginTitleAsync(id, lease, c), CommitPolicy.OnSuccess, ct));
    public Task<Result> FinishTitleAsync(Guid id, Guid lease, uint version, string? title, AssistantCallUsage? counts, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnFinishTitle", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(c => writer.FinishTitleAsync(id, lease, version, title, counts, c), CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess) await notifier.NotifyUpdatedAsync(id, ct);
            return saved;
        });
    public Task<Result> CheckpointAsync(Guid id, Guid lease, string? delta, AssistantCallUsage? counts, bool ended, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnCheckpoint", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(c => writer.CheckpointAsync(id, lease, delta, counts, ended, c), CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess && !string.IsNullOrEmpty(delta)) await notifier.NotifyUpdatedAsync(id, ct);
            return saved;
        });
    public Task<Result> HeartbeatAsync(Guid id, Guid lease, CancellationToken ct) =>
        // El latido solo renueva el lease: la guardia agendada al reclamar se vuelve a agendar sola al despertar (KAN-709).
        OperationLog.RunAsync(logger, clock, "AssistantTurnHeartbeat", () => unitOfWork.ExecuteInTransactionAsync(
            c => writer.HeartbeatAsync(id, lease, c), CommitPolicy.OnSuccess, ct));
    public Task<Result> RecordToolAsync(Guid id, Guid lease, string key, AssistantToolState state, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnToolState", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(
                c => writer.ToolStateAsync(id, lease, key, tools.Label(key), tools.LabelText(key), state, c), CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess) await notifier.NotifyUpdatedAsync(id, ct);
            return saved;
        });
    public Task<Result<AssistantToolExecution>> ExecuteToolAsync(Guid id, Guid lease, string key, JsonElement arguments, CancellationToken ct) =>
        ExecuteToolCoreAsync(id, lease, key, arguments, null, execution => execution, ct);

    public Task<Result<AssistantToolExecution>> ExecuteToolAsync(AssistantTurnExecution turn, string key, JsonElement arguments,
        Func<AssistantToolExecution, AssistantToolExecution> admit, CancellationToken ct) =>
        ExecuteToolCoreAsync(turn.TurnId, turn.LeaseId, key, arguments, turn.DocumentAuthoringExample, admit, ct, turn.Offer);

    public Task<Result<AssistantToolExecution>> ExecuteToolAsync(Guid id, Guid lease, string key, JsonElement arguments,
        StructuredAuthoringExampleOffer? example, Func<AssistantToolExecution, AssistantToolExecution> admit, CancellationToken ct) =>
        ExecuteToolCoreAsync(id, lease, key, arguments, example, admit, ct);

    private Task<Result<AssistantToolExecution>> ExecuteToolCoreAsync(Guid id, Guid lease, string key, JsonElement arguments,
        StructuredAuthoringExampleOffer? example, Func<AssistantToolExecution, AssistantToolExecution> admit, CancellationToken ct,
        AssistantToolOffer? offer = null) =>
        OperationLog.RunAsync<AssistantToolExecution>(logger, clock, "AssistantTurnTool", async () =>
        {
            var allowed = await builder.CheckAsync(id, lease, ct);
            if (allowed.IsFailure) return allowed.Error;
            if (!allowed.Value) return Domain.Assistant.AssistantErrors.TurnInProgress;
            // 0068 §6 y §8: las herramientas de acciones leen lo que selló el turno; una propuesta por turno, la guardada.
            var actions = AssistantActionTools.Handles(key) ? await builder.ActionsAsync(id, ct) : null;
            var reported = key == AssistantReportBuilder.ToolKey && await builder.ReportedAsync(id, ct);
            // ADR 0068 §5: la herramienta corre en su alcance READ ONLY y descartado; lo que deje en memoria nunca llega a la
            // transacción que después ata los sujetos.
            var result = AssistantAuthoringTools.Handles(key)
                ? await tools.ExecuteAuthoringAsync(key, arguments, await builder.AuthoringAsync(id, ct), ct, example)
                : await readOnly.RunAsync<AssistantTurnToolBuilder, Result<AssistantToolExecution>>(
                    (inner, c) => inner.ExecuteAsync(key, arguments, actions, reported, c, offer), ct);
            if (result.IsFailure) return result;
            var execution = admit(result.Value);
            allowed = await builder.CheckAsync(id, lease, ct);
            if (allowed.IsFailure) return allowed.Error;
            if (!allowed.Value) return Domain.Assistant.AssistantErrors.TurnInProgress;
            // 0068 §8 y ADR 0074 (pilar 2): la propuesta o el reporte aceptado se guarda con el mensaje, en la misma transacción
            // que ata sus sujetos.
            writer.Remember(execution.Requirement);
            foreach (var requirement in execution.AdditionalRequirements) writer.Remember(requirement);
            var bound = await unitOfWork.ExecuteInTransactionAsync(c => writer.BindSubjectsAsync(id, lease, execution.SubjectUserIds,
                execution.SubjectLabels, results.SaveOf(execution, writer.NeedsScreen), c,
                execution.SubjectMemberIds, execution.ScreenSource, execution.QueryKey, execution.Choices, arguments), CommitPolicy.OnSuccess, ct);
            if (bound.IsFailure) return bound.Error;
            return execution;
        });

    public Task<Result<IReadOnlyList<Microsoft.Extensions.AI.ChatMessage>>> PreloadScreenContextAsync(
        Guid turnId, Guid lease, AssistantMessageContextResponse screenContext,
        Func<IReadOnlyList<Microsoft.Extensions.AI.ChatMessage>, bool> fits, CancellationToken ct) =>
        OperationLog.RunAsync<IReadOnlyList<Microsoft.Extensions.AI.ChatMessage>>(logger, clock, "AssistantTurnScreenContext", async () =>
        {
            var allowed = await builder.CheckAsync(turnId, lease, ct);
            if (allowed.IsFailure) return allowed.Error;
            if (!allowed.Value) return AssistantErrors.TurnInProgress;

            var resolved = await readOnly.RunAsync<AssistantScreenContextResolver, AssistantScreenContextResolution?>(
                (resolver, c) => resolver.ResolveAsync(screenContext, data => fits(ScreenMessages(data)), c), ct);
            if (resolved is null) return Result.Success<IReadOnlyList<Microsoft.Extensions.AI.ChatMessage>>([]);
            if (resolved.SubjectUserIds.Count > 0 || resolved.SubjectMemberIds.Count > 0 || resolved.SubjectLabels.Count > 0
                || resolved.Source is not null || resolved.QueryKey is not null)
            {
                var bound = await unitOfWork.ExecuteInTransactionAsync(c => writer.BindSubjectsAsync(turnId, lease,
                    resolved.SubjectUserIds, resolved.SubjectLabels, null, c,
                    resolved.SubjectMemberIds, resolved.Source, resolved.QueryKey), CommitPolicy.OnSuccess, ct);
                if (bound.IsFailure) return bound.Error;
            }
            writer.Remember(resolved.Requirement);
            return Result.Success(ScreenMessages(resolved.DataJson));
        });

    private static IReadOnlyList<Microsoft.Extensions.AI.ChatMessage> ScreenMessages(string data) =>
    [
        new(Microsoft.Extensions.AI.ChatRole.Assistant,
            [new Microsoft.Extensions.AI.FunctionCallContent(AssistantScreenContextResolver.PreloadCallId, AssistantScreenContextResolver.PreloadKey)]),
        new(Microsoft.Extensions.AI.ChatRole.Tool,
            [new Microsoft.Extensions.AI.FunctionResultContent(AssistantScreenContextResolver.PreloadCallId, data)]),
    ];

    public Task<Result> CompleteAsync(Guid id, Guid lease, string status, string? code, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnComplete", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(c => writer.CompleteAsync(id, lease, status, code, c), CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess) await notifier.NotifyUpdatedAsync(id, ct);
            return saved;
        });
    public Task<Result> RecoverAsync(Guid id, Guid lease, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnRecover", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(c => writer.RecoverAsync(id, lease, c), CommitPolicy.OnSuccess, ct);
            if (saved.IsSuccess) await notifier.NotifyUpdatedAsync(id, ct);
            return saved;
        });
    public Task<Result<bool>> CanForwardAuthoringAsync(Guid id, Guid lease, IReadOnlySet<string> keys, CancellationToken ct) =>
        OperationLog.RunQuietAsync<bool>(logger, clock, "AssistantTurnCheckAuthoring", async () =>
        {
            var allowed = await builder.CheckAsync(id, lease, ct);
            if (allowed.IsFailure || !allowed.Value || keys.Count == 0) return allowed;
            var turn = await builder.AuthoringAsync(id, ct);
            return await tools.CanForwardAuthoringAsync(keys, turn, ct);
        });

    public Task<Result<bool>> CheckExecutionAsync(Guid id, Guid lease, CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "AssistantTurnCheck", () => builder.CheckAsync(id, lease, ct));
    public Task<Result<AssistantTurnRead>> ReadAsync(Guid id, int after, CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "AssistantTurnRead", () => builder.ReadAsync(id, after, ct));
    public Task<Result<IdempotentReplayResponse>> ReplayAsync(IdempotentReference reference, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AssistantTurnReplay", () => builder.ReplayAsync(reference, ct));
}

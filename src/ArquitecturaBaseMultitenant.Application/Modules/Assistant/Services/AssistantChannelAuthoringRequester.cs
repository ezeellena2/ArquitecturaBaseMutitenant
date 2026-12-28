using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Arma un formulario o un catálogo que pidió un empleado por WhatsApp: decide si lo pidió, llama al modelo con las herramientas de autoría
/// y revalida el vínculo de su cuenta antes de cada paso.
/// </summary>
internal sealed class AssistantChannelAuthoringRequester(AssistantChannelModelPolicy models, AssistantChannelContextResolver context,
    IAssistantChannelAuthoringProvider provider, IAssistantChannelLedgerService ledger, ILinkedChannelCapabilityReadOnlyScope linkedScope,
    IAssistantSettingsService settings, ITenantContext tenant, IOptions<AssistantOptions> options, TimeProvider clock,
    ILogger<AssistantChannelAuthoringRequester> logger) : IConversationAuthoringAgent
{
    public Task<Result<ConversationAuthoringDecision>> ProposeAsync(ConversationTurn turn, Guid linkedAccountId,
        StructuredAuthoringSpreadsheetInput? spreadsheet, ConversationAuthoringContinuation? continuation, bool alreadyClarified,
        Func<CancellationToken, Task<bool>> revalidateLink, CancellationToken ct) =>
        OperationLog.RunAsync<ConversationAuthoringDecision>(logger, clock, "ProposeChannelAuthoring", () =>
            ProposeCoreAsync(turn, new(linkedAccountId, spreadsheet, continuation, alreadyClarified, revalidateLink), ct));

    private async Task<Result<ConversationAuthoringDecision>> ProposeCoreAsync(ConversationTurn turn, AuthoringInput input, CancellationToken ct)
    {
        if (turn.TurnId == Guid.Empty || turn.ChannelId == Guid.Empty || turn.ChannelConversationId == Guid.Empty
            || tenant.TenantId is not { } organizationId || !await input.RevalidateLink(ct))
            return AssistantErrors.TurnNotFound;
        var place = await context.ReadAsync(ct);
        if (place is null) return ConversationAgentErrors.Unavailable;
        var tools = await linkedScope.RunForLinkedAccountAsync<AssistantChannelAuthoringToolInvoker, AssistantChannelAuthoringTools>(
            input.LinkedAccountId, (inner, token) => inner.BuildAsync(token), ct);
        if (tools.IsFailure) return tools.Error;
        var configured = await models.ResolveAuthoringAsync(ct);
        if (configured.IsFailure) return configured.Error;
        var model = configured.Value;
        var messages = BuildMessages(turn, tools.Value, input.Continuation is not null, input.AlreadyClarified, clock.GetUtcNow().UtcDateTime);
        IReadOnlyList<AITool> classification = [AssistantChannelAuthoringIntentPolicy.Declare(tools.Value.Culture)];
        if (!provider.Fits(model.Binding, messages, classification)) return ConversationAgentErrors.ProviderFailed;
        var opened = await provider.OpenAuthoringAsync(model.Binding, ct);
        if (opened.IsFailure)
        {
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, opened.Error.Code, model.Version, ct);
            return ConversationAgentErrors.ProviderFailed;
        }
        using var client = opened.Value;
        var binding = new AssistantFinancialBinding(null, Access.Business, organizationId, turn.ChannelId, turn.ChannelConversationId);
        var workTurn = turn with { TurnId = WorkId(turn.TurnId) };
        var admitted = await ledger.AdmitAsync(workTurn, binding, model, place, ct);
        if (admitted.IsSuccess && admitted.Value.Id != workTurn.TurnId)
            admitted = await ledger.AdmitAsync(workTurn, binding, model, place, ct);
        if (admitted.IsFailure) return ChannelError(admitted.Error);
        if (admitted.Value is { IsTerminal: false, CallSequence: > 0 }) return ConversationAgentErrors.Retryable;
        if (!Matches(admitted.Value, workTurn, model)) return ConversationAgentErrors.Uncertain;

        var run = new AuthoringRun(workTurn, binding, model, messages, tools.Value, input);
        Result<ConversationAuthoringDecision> result;
        try { result = await RunCallsAsync(run, client, classification, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { result = ConversationAgentErrors.Uncertain; }
        catch (CapabilityTimeoutException) { result = ConversationAgentErrors.ProviderFailed; }
        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        if (run.Started || result.IsFailure && result.Error.Code != ConversationAgentErrors.RetryableCode)
        {
            var saved = await ledger.FinishAuthoringAsync(workTurn, binding, run.Lease, result.IsSuccess, finish.Token);
            if (saved.IsFailure) return ConversationAgentErrors.Uncertain;
        }
        if (run.ProviderAnswered)
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, run.ProviderFailure, model.Version, finish.Token);
        return result;
    }

    private async Task<Result<ConversationAuthoringDecision>> RunCallsAsync(AuthoringRun run, IChatClient client, IReadOnlyList<AITool> classification,
        CancellationToken ct)
    {
        var first = await SendAsync(run, client, 1, classification, ct);
        if (first.IsFailure) return first.Error;
        var calls = Calls(first.Value);
        var intent = AssistantChannelAuthoringIntentPolicy.Parse(calls, run.Input.Continuation is not null);
        if (intent == AssistantChannelAuthoringIntent.Normal) return new ConversationAuthoringDecision();
        if (intent == AssistantChannelAuthoringIntent.Clarify)
        {
            if (!run.Tools.Keys.Contains(AssistantAuthoringTools.ProposeForm) && !run.Tools.Keys.Contains(AssistantAuthoringTools.ProposeCatalog))
                return new ConversationAuthoringDecision();
            return run.Input.AlreadyClarified ? new ConversationAuthoringDecision(Handoff: true)
                : new ConversationAuthoringDecision(Clarification: AssistantChannelAuthoringIntentPolicy.Question(calls[0]));
        }
        var selected = intent == AssistantChannelAuthoringIntent.Continue
            ? (run.Input.Continuation!.Kind == StructuredAuthoringKind.Form ? AssistantChannelAuthoringIntent.Form : AssistantChannelAuthoringIntent.Catalog)
            : intent;
        var tools = run.Tools.Restrict(selected);
        run.Messages.AddRange(first.Value.Messages);
        run.Messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(calls[0].CallId, intent.ToString())]));
        if (intent == AssistantChannelAuthoringIntent.Continue)
            run.Messages.Add(new ChatMessage(ChatRole.User, AssistantProviderJson.Serialize(new { kind = "previousDraft", draft = run.Input.Continuation!.Draft })));
        if (run.Input.Spreadsheet is { } spreadsheet)
            run.Messages.Add(new ChatMessage(ChatRole.User, AssistantProviderJson.Serialize(new { kind = "spreadsheet", sample = spreadsheet.Sample })));

        for (var sequence = 2; sequence <= AssistantTechnicalLimits.MaxCallsPerTurn; sequence++)
        {
            var response = await SendAsync(run, client, sequence, tools.Definitions, ct);
            if (response.IsFailure) return response.Error;
            calls = Calls(response.Value);
            if (calls.Length == 0) return new ConversationAuthoringDecision();
            if (calls.Length > AssistantTechnicalLimits.MaxToolCallsPerStep) return ConversationAgentErrors.ProviderFailed;
            run.Messages.AddRange(response.Value.Messages);
            var results = await ExecuteToolsAsync(run, selected, tools.Keys, calls, ct);
            if (results.IsFailure) return results.Error;
            if (results.Value is { } decided) return decided;
        }
        return ConversationAgentErrors.ProviderFailed;
    }

    private async Task<Result<AssistantChannelAuthoringProviderResponse>> SendAsync(AuthoringRun run, IChatClient client, int sequence,
        IReadOnlyList<AITool> tools, CancellationToken ct)
    {
        if (!await run.Input.RevalidateLink(ct)) return AssistantErrors.TurnNotFound;
        if (!provider.Fits(run.Model.Binding, run.Messages, tools)) return ConversationAgentErrors.ProviderFailed;
        var started = await ledger.BeginAuthoringCallAsync(run.Turn, run.Binding, run.Lease, sequence, ct);
        if (started.IsFailure) return ChannelError(started.Error);
        run.Started = true;
        var response = await provider.InvokeAuthoringAsync(client, run.Messages, tools, ct);
        run.ProviderAnswered = true;
        run.ProviderFailure = response.FailureCode;
        var settled = await ledger.SettleAuthoringCallAsync(run.Turn, run.Binding, run.Lease, sequence, response.Usage, ct);
        if (settled.IsFailure) return ConversationAgentErrors.Uncertain;
        if (response.FailureCode is not null) return ConversationAgentErrors.ProviderFailed;
        return await run.Input.RevalidateLink(ct) ? response : Result.Failure<AssistantChannelAuthoringProviderResponse>(AssistantErrors.TurnNotFound);
    }

    private static FunctionCallContent[] Calls(AssistantChannelAuthoringProviderResponse response) =>
        [.. response.Messages.SelectMany(message => message.Contents.OfType<FunctionCallContent>())];

    private async Task<Result<ConversationAuthoringDecision?>> ExecuteToolsAsync(AuthoringRun run, AssistantChannelAuthoringIntent intent,
        IReadOnlySet<string> offered, IReadOnlyList<FunctionCallContent> calls, CancellationToken ct)
    {
        var responses = new List<AIContent>();
        foreach (var call in calls)
        {
            if (!await run.Input.RevalidateLink(ct)) return AssistantErrors.TurnNotFound;
            var execution = await linkedScope.RunForLinkedAccountAsync<AssistantChannelAuthoringToolInvoker, AssistantToolExecution>(
                run.Input.LinkedAccountId, (inner, token) => inner.ExecuteAsync(call, offered, run.Input.Spreadsheet, token), ct);
            if (execution.IsFailure) return execution.Error;
            var tool = execution.Value;
            if (tool.Authoring is { } drafted) return new ConversationAuthoringDecision(drafted.Proposal);
            if (tool.VerifiedDecline is { } declined)
            {
                var kind = intent == AssistantChannelAuthoringIntent.Form ? StructuredAuthoringKind.Form : StructuredAuthoringKind.Catalog;
                return declined.Kind == kind ? new ConversationAuthoringDecision(Decline: declined) : ConversationAgentErrors.ProviderFailed;
            }
            responses.Add(new FunctionResultContent(call.CallId, tool.Data));
        }
        run.Messages.Add(new ChatMessage(ChatRole.Tool, responses));
        return Result.Success<ConversationAuthoringDecision?>(null);
    }

    private static bool Matches(AssistantTurnWork work, ConversationTurn turn, AssistantChannelModel model) =>
        work.Id == turn.TurnId && work.OffersChannelAuthoring() && !work.IsTerminal && work.CallSequence == 0
        && work.ModelId == model.Binding.ModelId && work.ProviderModelId == model.Binding.ProviderModelId
        && work.Effort == model.Binding.Effort.ToString()
        && (work.Funding == AssistantKeyFunding.OwnKey) == (model.Binding.Mode == AssistantMode.OwnKey);

    private static Guid WorkId(Guid turnId) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"whatsapp-authoring:{turnId:N}")).AsSpan(0, 16));

    private static List<ChatMessage> BuildMessages(ConversationTurn turn, AssistantChannelAuthoringTools tools, bool canContinue, bool alreadyClarified, DateTime nowUtc)
    {
        var system = Resources.AssistantTexts.ResourceManager.GetString("Runtime.SystemPrompt", tools.Culture)
            ?? throw new InvalidOperationException("The assistant system resource is missing.");
        var instruction = Resources.AssistantTexts.ResourceManager.GetString("Runtime.ChannelAuthoringPrompt", tools.Culture)
            ?? throw new InvalidOperationException("The channel authoring resource is missing.");
        var flags = AssistantProviderJson.Serialize(new { canContinue, alreadyClarified });
        var messages = new List<ChatMessage> { new(ChatRole.System, system + "\n\n" + instruction + "\n" + flags) };
        messages.AddRange(AssistantChannelTurnBuilder.StableMessages(turn.Messages.Where(message => message.AtUtc > nowUtc.AddHours(-24))
            .ToArray(), turn.TurnId).Select(message => new ChatMessage(message.IsIncoming ? ChatRole.User : ChatRole.Assistant, message.Text)));
        return messages;
    }

    private static Error ChannelError(Error error) => error.Code switch
    {
        AssistantErrors.LimitMonthlyReachedCode => ConversationAgentErrors.MonthlyLimitReached,
        _ when error.Code == AssistantErrors.TurnInProgress.Code => ConversationAgentErrors.Retryable,
        _ => ConversationAgentErrors.ProviderFailed,
    };

    private sealed record AuthoringInput(Guid LinkedAccountId, StructuredAuthoringSpreadsheetInput? Spreadsheet,
        ConversationAuthoringContinuation? Continuation, bool AlreadyClarified, Func<CancellationToken, Task<bool>> RevalidateLink);

    private sealed record AuthoringRun(ConversationTurn Turn, AssistantFinancialBinding Binding, AssistantChannelModel Model,
        List<ChatMessage> Messages, AssistantChannelAuthoringTools Tools, AuthoringInput Input)
    {
        internal Guid Lease { get; } = Guid.NewGuid();
        internal bool Started { get; set; }
        internal bool ProviderAnswered { get; set; }
        internal string? ProviderFailure { get; set; }
    }
}

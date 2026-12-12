using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAgentSimulationRequester(IExecutionActorFactory actors, AssistantAgentSimulationBuilder preparation, IAssistantChannelLedgerService ledger, IAssistantSettingsService settings,
    IAssistantChannelProvider provider, TimeProvider clock,
    IOptions<AssistantOptions> options) : IAssistantAgentSimulation
{
    public async Task<Result<ConversationAgentTestResult>> SimulateAsync(ConversationAgentConfig config, ConversationAgentTest request, CancellationToken ct)
    {
        if (config.Profile is null || ConversationCasePolicy.LimitsFor(config, request.Inbox).AllowedActions is { Count: 0 })
            return new ConversationAgentTestResult([new(null, null, null, new(ConversationActionKind.Ignore, null, null, null))]);
        var actor = await actors.CaptureAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (actor.Value.Access != Access.Business) return AssistantErrors.ChannelUnavailable;
        var prepared = await preparation.PrepareAsync(config, request, ct);
        if (prepared.IsFailure) return prepared.Error;
        var (turn, place, model, messages) = prepared.Value;
        if (!provider.Fits(model.Binding, messages)) return AssistantErrors.ProviderContextTooLarge;
        var opened = await provider.OpenAsync(model.Binding, ct);
        if (opened.IsFailure)
        {
            await settings.RecordProviderOutcomeAsync(model.Binding.Mode, opened.Error.Code, model.Version, ct);
            return AssistantErrors.ProviderUnavailable;
        }
        using var client = opened.Value;
        var started = await ledger.BeginPreviewAsync(turn.TurnId, actor.Value, model, place, model.DailyLimit, ct);
        if (started.IsFailure) return started.Error;

        AssistantChannelProviderResponse response;
        try { response = await provider.InvokeAsync(client, messages, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { response = new(null, null, AssistantErrors.ProviderUncertainCode); }
        using var finish = new CancellationTokenSource(options.Value.FinalizationTimeout, clock);
        var proposed = response.FailureCode is null ? AssistantChannelProposalPolicy.Parse(response.Text, turn, config) : null;
        var binding = new AssistantFinancialBinding(actor.Value.OwnerUserId, actor.Value.Access, actor.Value.TenantId);
        var saved = await ledger.FinishPreviewAsync(started.Value, binding, response, proposed is not null, finish.Token);
        if (saved.IsFailure) return saved.Error;
        await settings.RecordProviderOutcomeAsync(model.Binding.Mode, response.FailureCode, model.Version, finish.Token);
        return proposed is null ? AssistantErrors.ProviderUnavailable : new ConversationAgentTestResult(
            proposed.Actions.Select(action => Preview(action, config, turn.Candidates)).ToArray());
    }

    private static ConversationAgentTestAction Preview(ConversationProposedAction action, ConversationAgentConfig config,
        IReadOnlyList<StructuredFormOfferCandidate> candidates)
    {
        var selectedCase = action.CaseId is { } caseId
            ? ConversationCasePolicy.WithOfferedForms(config.Cases.Where(item => item.Id == caseId), candidates).SingleOrDefault()
            : null;
        var form = action.DefinitionId is { } target ? candidates.FirstOrDefault(candidate => candidate.DefinitionId == target) : null;
        var preview = new ConversationAgentPreview(action.Kind,
            action.Kind is ConversationActionKind.ExactReply or ConversationActionKind.AskButtons
                ? selectedCase?.Action.Text ?? action.Reply : action.Reply,
            selectedCase?.Action.Buttons, form is null ? null : new ConversationOfferedFormPreview(form.DefinitionId, form.Name, PreviewPrefill(action, form)));
        return new ConversationAgentTestAction(action.CaseId, action.Why, action.Used, preview);
    }

    private static ConversationPrefillPreview[] PreviewPrefill(ConversationProposedAction action, StructuredFormOfferCandidate form)
    {
        var labels = form.Questions.ToDictionary(question => question.FieldId, question => question.Label);
        return action.Prefill.Where(value => labels.ContainsKey(value.FieldId))
            .Select(value => new ConversationPrefillPreview(value.FieldId, labels[value.FieldId],
                JsonSerializer.SerializeToElement((object?)value.Text ?? (object?)value.Number ?? (object?)value.Date
                    ?? (object?)value.Bool ?? (value.Choices is [{ } choice, ..] ? choice.ChoiceId : null)))).ToArray();
    }
}

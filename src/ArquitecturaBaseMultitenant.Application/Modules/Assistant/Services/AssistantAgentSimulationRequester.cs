using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Prueba la propuesta con el acceso del operador y las fuentes del canal, sin enviar al chat.</summary>
internal sealed class AssistantAgentSimulationRequester(IExecutionActorFactory actors, AssistantAgentSimulationBuilder preparation,
    AssistantOperatorChannelRequester requester, ITimeZoneService zones) : IAssistantAgentSimulation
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
        var localDate = AssistantChannelTurnBuilder.LocalDate(turn, place, zones);
        var proposed = await requester.ExecuteAsync(turn.TurnId, actor.Value, model, place, messages,
            text => AssistantChannelProposalPolicy.Parse(text, turn, config, out _, place.Culture,
                AssistantChannelTurnBuilder.RequestTime(messages), localDate), ct);
        return proposed.IsFailure ? proposed.Error : new ConversationAgentTestResult(
            proposed.Value.Actions.Select(action => Preview(action, config, turn.Candidates)).ToArray());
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

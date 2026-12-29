using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Actions;

/// <summary>Restringe el plan al catálogo ofrecido en este turno y a las acciones que siguen habilitadas.</summary>
internal sealed record WhatsAppConversationMenu(IReadOnlyList<ConversationAllowedAction> Actions, IReadOnlyList<Guid> CaseIds,
    ConversationInputKind? Input, string Culture);

/// <summary>Limita las propuestas del motor a las acciones vigentes de la bandeja y del turno.</summary>
internal sealed class ConversationActionCatalog
{
    private readonly Dictionary<ConversationActionKind, IConversationAction> _strategies;

    public ConversationActionCatalog(IEnumerable<IConversationAction> strategies)
    {
        var declared = strategies.GroupBy(action => action.Kind).ToArray();
        if (declared.Length != Enum.GetValues<ConversationActionKind>().Length ||
            declared.Any(group => !Enum.IsDefined(group.Key) || group.Skip(1).Any()))
            throw new InvalidOperationException("Exactly one strategy is required for each conversation action.");
        _strategies = declared.ToDictionary(group => group.Key, group => group.Single());
    }

    internal WhatsAppConversationMenu Seal(ConversationAgentConfig config, StructuredConversationInbox inbox,
        ConversationInputKind? input, IReadOnlyList<StructuredFormOfferCandidate> candidates, string culture)
    {
        var cases = ConversationCasePolicy.WithOfferedForms(ConversationCasePolicy.ActiveCases(config, inbox, input), candidates)
            .Where(item => _strategies[item.Action.Kind].CanSealInCaseMenu).ToArray();
        var available = cases.Select(item => item.Action.Kind).ToHashSet();
        if (input != ConversationInputKind.Document && ConversationCasePolicy.Allows(config, inbox, ConversationActionKind.AnswerFromKnowledge))
            available.Add(ConversationActionKind.AnswerFromKnowledge);
        if (ConversationCasePolicy.Allows(config, inbox, ConversationActionKind.Handoff)) available.Add(ConversationActionKind.Handoff);
        if (ConversationCasePolicy.Allows(config, inbox, ConversationActionKind.Ignore)) available.Add(ConversationActionKind.Ignore);
        if (candidates.Count > 0 && ConversationCasePolicy.Allows(config, inbox, ConversationActionKind.OfferForm))
            available.Add(ConversationActionKind.OfferForm);
        return new([.. available.Order().Select(kind => new ConversationAllowedAction(kind,
            WhatsAppTexts.Get(_strategies[kind].DescriptionKey, culture)))], [.. cases.Select(item => item.Id)], input, culture);
    }

    internal Result<IReadOnlyList<WhatsAppPlannedAction>> Plan(ConversationTurn turn, WhatsAppConversationMenu menu,
        ConversationAgentConfig current, ConversationProposal proposal, ConversationAgentInboxLimits limits)
    {
        if (current.Profile is not { } profile || proposal.Actions is not { Count: >= 1 and <= 3 } supplied)
            return WhatsAppAssistantErrors.ReplyNotAllowed;

        var allowed = menu.Actions.Select(action => action.Kind).ToHashSet();
        var sealedCases = menu.CaseIds.ToHashSet();
        var activeCases = ConversationCasePolicy.WithOfferedForms(ConversationCasePolicy.ActiveCases(current, turn.Inbox, menu.Input),
            turn.Candidates).ToDictionary(item => item.Id);
        var planned = new List<WhatsAppPlannedAction>(supplied.Count);
        foreach (var action in supplied)
        {
            if (action is null || !allowed.Contains(action.Kind) || !ConversationCasePolicy.Allows(current, turn.Inbox, action.Kind))
                return WhatsAppAssistantErrors.ReplyNotAllowed;
            var strategy = _strategies[action.Kind];
            if (strategy.MustBeAlone && supplied.Count != 1) return WhatsAppAssistantErrors.ReplyNotAllowed;

            var active = action.CaseId is { } id && sealedCases.Contains(id) ? activeCases.GetValueOrDefault(id) : null;
            if (action.CaseId is not null && active?.Action.Kind != action.Kind) return WhatsAppAssistantErrors.ReplyNotAllowed;
            if (action.Kind == ConversationActionKind.Handoff && active is null &&
                !ConversationCasePolicy.RequestsPerson(turn.Messages.LastOrDefault(item => item.Id == turn.TurnId && item.IsIncoming)?.Text))
                return WhatsAppAssistantErrors.ReplyNotAllowed;

            var result = strategy.Plan(action, new(active?.Action, profile, limits, turn.Candidates, menu.Culture));
            if (result.IsFailure) return result.Error;
            planned.Add(result.Value with { CaseName = active?.Name });
        }

        return planned;
    }
}

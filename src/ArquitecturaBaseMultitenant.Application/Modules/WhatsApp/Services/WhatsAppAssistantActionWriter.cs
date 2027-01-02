using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Guarda la acción de la conversación y su salida asociada en la transacción del turno.</summary>
internal sealed class WhatsAppAssistantActionWriter(IWhatsAppAssistantActionRepository actions,
    IWhatsAppAssistantFormOfferIssuer forms, WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages,
    WhatsAppHandoffWriter handoff, WhatsAppGuidanceWriter guidance, WhatsAppSuggestionWriter? suggestions = null)
{
    internal Task<Result> WriteGuidanceAsync(WhatsAppChat chat, Guid turnId, ConversationAgentConfig config,
        WhatsAppNeedsPersonReason? reason, DateTime nowUtc, CancellationToken ct) =>
        guidance.WriteAsync(chat, turnId, config, reason, nowUtc, ct);

    internal Task RestoreExpiredAsync(WhatsAppChat chat, Guid inboundId, CancellationToken ct) =>
        handoff.RestoreExpiredAsync(chat, inboundId, ct);

    internal void SaveDraft(WhatsAppChat chat, Guid turnId, string text, DateTime nowUtc, Guid? agentId)
    {
        var action = WhatsAppAssistantAction.Suggest(chat.Id, turnId, nameof(ConversationActionKind.AnswerFromKnowledge),
            new WhatsAppAssistantActionDetails(text, null, null).Write(), nowUtc, agentId);
        actions.Add(action);
        chat.SetAssistantDraft(action.Id);
    }

    internal async Task<Result> WriteAsync(WhatsAppChat chat, ConversationTurn turn, ConversationAgentConfig config,
        IReadOnlyList<WhatsAppPlannedAction> plan,
        WhatsAppAssistantReplyWindow? window, IReadOnlyDictionary<WhatsAppConversationCharge, WhatsAppAssistantReservation> reservations,
        DateTime nowUtc, CancellationToken ct, IReadOnlyDictionary<Guid, Guid>? suggestedActions = null)
    {
        // Se valida el plan completo antes de encolar la primera salida. Cada entrega conserva su propia autorización.
        var orient = plan.Any(IsAnswer) && turn.Messages.LastOrDefault(item => item.Id == turn.TurnId)?.Kind != ConversationInputKind.Document;
        var context = orient ? await guidance.CaptureAsync(chat, turn.AgentId, config, plan, ct) : null;
        if (orient && (context is null || window is null)) return WhatsAppAssistantErrors.ReplyNotAllowed;
        var last = context is { Interactive: true } ? plan.Last(IsAnswer) : null;
        for (var position = 0; position < plan.Count; position++)
        {
            var step = plan[position];
            var menu = context is not null && IsAnswer(step) ? context with
            {
                Interactive = ReferenceEquals(step, last),
                RequiresKnowledge = step.Kind == ConversationActionKind.AnswerFromKnowledge,
            } : null;
            var details = new WhatsAppAssistantActionDetails(step.Text, step.Proposal.Why, step.Proposal.Used,
                menu is null ? step.Buttons : null, step.CaseName)
            {
                AppOnlyFormId = step.AppOnlyFormId,
                ResponseMenu = menu,
            }.Write();
            var action = WhatsAppAssistantAction.Decide(chat.Id, turn.TurnId, position, step.Kind.ToString(), step.Proposal.CaseId,
                step.Candidate?.DefinitionId, details, nowUtc, turn.AgentId);
            if (menu is not null && window is not null && step.Text is { } text)
                await guidance.SendAsync(chat, action, window, text, menu, nowUtc, ct);
            else
            {
                var issued = await IssueAsync(chat, action, step, window, nowUtc, suggestedActions, ct);
                if (issued.IsFailure) return issued;
            }
            if (reservations.TryGetValue(step.Charge, out var reservation))
                action.SealQuota((int)reservation.Key.Purpose, reservation.Key.WindowKey, reservation.Key.SubjectHash);
            actions.Add(action);
        }

        return Result.Success();
    }

    private static bool IsAnswer(WhatsAppPlannedAction step) =>
        step is { Text: not null, AppOnlyFormId: null } &&
        step.Kind is ConversationActionKind.AnswerFromKnowledge or ConversationActionKind.ExactReply;

    private async Task<Result> IssueAsync(WhatsAppChat chat, WhatsAppAssistantAction action, WhatsAppPlannedAction step,
        WhatsAppAssistantReplyWindow? window, DateTime nowUtc, IReadOnlyDictionary<Guid, Guid>? suggestedActions, CancellationToken ct)
    {
        if (step.Candidate is { } candidate)
        {
            var offer = suggestions is not null && suggestedActions?.GetValueOrDefault(candidate.DefinitionId) is { } source && source != Guid.Empty
                ? await suggestions.IssueAssistantAsync(chat, source, candidate.DefinitionId, candidate.VersionId, nowUtc, action.AgentId, ct)
                : await forms.IssueAsync(chat, candidate.DefinitionId, candidate.VersionId, step.Proposal.Prefill, action.AgentId, ct);
            if (offer.IsFailure) return offer.Error;
            action.SealDelivery(offer.Value.MessageId, offer.Value.OutboxMessageId);
        }
        else if (step.Kind == ConversationActionKind.Handoff)
        {
            if (await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.RequestedPerson, step.Text, nowUtc, ct,
                tracked: step.AppOnlyFormId is not null) is { } receipt)
                action.SealDelivery(receipt.MessageId, receipt.OutboxMessageId);
        }
        else if (step.Text is { } text)
        {
            if (window is null) throw new InvalidOperationException("The assistant reply needs a prepared window.");
            IReadOnlyList<WhatsAppReplyButton>? buttons = step.Buttons.Count == 0 ? null :
                [.. step.Buttons.Select((button, index) => new WhatsAppReplyButton(WhatsAppAssistantButtonPayload.Create(action.Id, index), button.Text))];
            var outboxId = replies.IssueAssistant(chat, window, text, buttons, tracked: true);
            var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, outboxId, null, nowUtc, ct);
            action.SealDelivery(message.Id, outboxId);
        }

        return Result.Success();
    }
}

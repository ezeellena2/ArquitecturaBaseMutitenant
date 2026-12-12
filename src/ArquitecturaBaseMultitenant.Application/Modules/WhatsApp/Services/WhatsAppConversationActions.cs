using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class OfferFormConversationAction : IConversationAction
{
    public ConversationActionKind Kind => ConversationActionKind.OfferForm;
    public bool MustBeAlone => true;

    public Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context)
    {
        if (proposal.DefinitionId is not { } definition || (context.Case is { } configured && configured.FormId != definition) ||
            context.Candidates.FirstOrDefault(form => form.DefinitionId == definition) is not { } candidate)
            return WhatsAppAssistantErrors.ReplyNotAllowed;
        return new WhatsAppPlannedAction(proposal, WhatsAppConversationCharge.Offer) { Candidate = candidate };
    }
}

internal sealed class ExactReplyConversationAction : IConversationAction
{
    public ConversationActionKind Kind => ConversationActionKind.ExactReply;

    public Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context) =>
        context.Case?.Text is { } text && !string.IsNullOrWhiteSpace(text)
            ? new WhatsAppPlannedAction(proposal, WhatsAppConversationCharge.Reply) { Text = text }
            : WhatsAppAssistantErrors.ReplyNotAllowed;
}

internal sealed class AnswerFromKnowledgeConversationAction : IConversationAction
{
    public ConversationActionKind Kind => ConversationActionKind.AnswerFromKnowledge;

    public Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context)
    {
        var validated = WhatsAppReplyPolicy.Check(proposal.Reply, context.Limits.MaxReplyLength);
        return validated.IsFailure ? validated.Error :
            new WhatsAppPlannedAction(proposal, WhatsAppConversationCharge.Reply) { Text = validated.Value };
    }
}

internal sealed class AskButtonsConversationAction : IConversationAction
{
    public ConversationActionKind Kind => ConversationActionKind.AskButtons;

    public Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context)
    {
        if (context.Case is not { Buttons: { Count: >= 1 and <= ConversationAgentContractLimits.MaxButtons } buttons } configured ||
            buttons.Any(button => button is null || string.IsNullOrWhiteSpace(button.Id) || string.IsNullOrWhiteSpace(button.Text)) ||
            buttons.Select(button => button.Id).Distinct(StringComparer.Ordinal).Count() != buttons.Count)
            return WhatsAppAssistantErrors.Button;
        var safeButtons = new List<SealedWhatsAppConversationButton>(buttons.Count);
        foreach (var button in buttons)
        {
            if (button.FormId is not { } definitionId) safeButtons.Add(new(button.Text));
            else if (context.Candidates.FirstOrDefault(candidate => candidate.DefinitionId == definitionId) is { } matched)
                safeButtons.Add(new(button.Text, matched.DefinitionId, matched.VersionId));
        }
        if (safeButtons.Count == 0) return WhatsAppAssistantErrors.Button;

        var charge = safeButtons.Any(button => button.DefinitionId is not null) ? WhatsAppConversationCharge.Offer : WhatsAppConversationCharge.Reply;
        return new WhatsAppPlannedAction(proposal, charge)
        {
            Text = string.IsNullOrWhiteSpace(configured.Text) ? WhatsAppTexts.Get("Assistant.ButtonQuestion", context.Culture) : configured.Text,
            Buttons = safeButtons,
        };
    }
}

internal sealed class HandoffConversationAction : IConversationAction
{
    public ConversationActionKind Kind => ConversationActionKind.Handoff;

    public Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context) =>
        new WhatsAppPlannedAction(proposal, WhatsAppConversationCharge.None) { Text = context.Profile.HandoffMessage };
}

internal sealed class IgnoreConversationAction : IConversationAction
{
    public ConversationActionKind Kind => ConversationActionKind.Ignore;

    public Result<WhatsAppPlannedAction> Plan(ConversationProposedAction proposal, WhatsAppConversationActionContext context) =>
        new WhatsAppPlannedAction(proposal, WhatsAppConversationCharge.None);
}

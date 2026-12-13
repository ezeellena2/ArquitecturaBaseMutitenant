using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAuthoringProposalWriter(IWhatsAppAssistantActionRepository actions, WhatsAppReplyIssuer replies,
    WhatsAppConversationMessageWriter messages, ITenantContext tenant, IPublicOrigin origin)
{
    private static readonly JsonSerializerOptions ProposalJson = new(JsonSerializerDefaults.Web);

    internal async Task<bool> WriteAsync(WhatsAppChat chat, ConversationTurn turn, StructuredAuthoringProposal proposal,
        CultureProfile culture, DateTime nowUtc, CancellationToken ct)
    {
        if (chat.AttentionMode != WhatsAppAttentionMode.Assistant || chat.Id != turn.ChannelConversationId ||
            turn.TurnId != proposal.TurnId || proposal.Channel != StructuredAuthoringChannel.WhatsApp ||
            Plan(proposal, culture) is not { } plan ||
            await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window)
            return false;

        var details = new WhatsAppAssistantActionDetails(plan.Summary, null, null, [.. plan.Labels.Select(label =>
            new SealedWhatsAppConversationButton(label))]).Write();
        var action = WhatsAppAssistantAction.Decide(chat.Id, turn.TurnId, 0, nameof(ConversationActionKind.ProposeAuthoring), null, null, details, nowUtc, turn.AgentId);
        action.SealAuthoringProposal(proposal.Id, JsonSerializer.Serialize(proposal, ProposalJson));
        var buttons = plan.Labels.Count == 0 ? null : plan.Labels.Select((label, position) =>
            new WhatsAppReplyButton(WhatsAppAssistantButtonPayload.Create(action.Id, position), label)).ToArray();
        var outboxId = replies.IssueAssistant(chat, window.Value, plan.Summary, buttons, tracked: true);
        var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, plan.Summary, outboxId, null, nowUtc, ct);
        action.SealDelivery(message.Id, outboxId);
        actions.Add(action);
        return true;
    }

    private (string Summary, IReadOnlyList<string> Labels)? Plan(StructuredAuthoringProposal proposal, CultureProfile culture)
    {
        if (proposal.Kind == StructuredAuthoringKind.CatalogImport)
        {
            if (proposal.CatalogId is not { } catalog || proposal.Spreadsheet is null || origin.Value is null) return null;
            var url = origin.Absolute(StructuredAuthoringReviewLink.ForCatalogImport(catalog, tenant.RequiredTenantId, proposal));
            return WhatsAppAuthoringSummaryBuilder.CatalogImportReview(proposal, culture, url) is { } review ? (review, []) : null;
        }
        return ProposeAuthoringConversationAction.Build(proposal, culture) is { } plan
            ? (plan.Summary, [plan.Create, plan.Change]) : null;
    }
}

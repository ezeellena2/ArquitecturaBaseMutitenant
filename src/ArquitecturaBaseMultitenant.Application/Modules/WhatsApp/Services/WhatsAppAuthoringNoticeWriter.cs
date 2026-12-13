using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAuthoringNoticeWriter(IWhatsAppAssistantActionRepository actions, WhatsAppReplyIssuer replies,
    WhatsAppConversationMessageWriter messages, IPublicOrigin origin, ITenantContext tenant, TimeProvider clock)
{
    internal const string ClarificationKind = "AuthoringClarification";

    internal Task<bool> WriteClarificationAsync(WhatsAppChat chat, ConversationTurn turn, Guid owner, string question,
        CancellationToken ct) => WriteAsync(chat, turn, ClarificationKind, question, owner, ct);

    internal async Task<bool> WriteAsync(WhatsAppChat chat, ConversationTurn turn, StructuredAuthoringDecline decline, CultureProfile culture,
        CancellationToken ct)
    {
        return Text(decline, culture) is { } notice && await WriteAsync(chat, turn, "AuthoringDecline", notice, null, ct);
    }

    private async Task<bool> WriteAsync(WhatsAppChat chat, ConversationTurn turn, string kind, string notice, Guid? owner,
        CancellationToken ct)
    {
        if (await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window)
            return false;

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var details = new WhatsAppAssistantActionDetails(notice, null, null, []) { AuthoringQuestionFor = owner }.Write();
        var action = WhatsAppAssistantAction.Decide(chat.Id, turn.TurnId, 0, kind, null, null, details, nowUtc, turn.AgentId);
        var outboxId = replies.IssueAssistant(chat, window.Value, notice, buttons: null, tracked: true);
        var outbound = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, notice, outboxId, null, nowUtc, ct);
        action.SealDelivery(outbound.Id, outboxId);
        actions.Add(action);
        return true;
    }

    private string? Text(StructuredAuthoringDecline decline, CultureProfile culture)
    {
        var form = decline.Kind == StructuredAuthoringKind.Form;
        if (decline.Reason == StructuredAuthoringDeclineReason.Permission)
            return WhatsAppTexts.Get(form ? "Authoring.PermissionForm" : "Authoring.PermissionCatalog", culture);
        if (decline.ExistingId is not { } existing) return null;
        if (origin.Value is null) return WhatsAppTexts.Get(form ? "Authoring.ExistingForm" : "Authoring.ExistingCatalog", culture);
        var path = StructuredAuthoringReviewLink.For(decline.Kind, existing, tenant.RequiredTenantId);
        return WhatsAppTexts.Format(form ? "Authoring.ExistingFormLink" : "Authoring.ExistingCatalogLink", culture, origin.Absolute(path));
    }
}

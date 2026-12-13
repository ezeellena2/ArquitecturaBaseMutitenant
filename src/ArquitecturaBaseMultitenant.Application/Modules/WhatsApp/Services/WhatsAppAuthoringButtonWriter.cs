using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAuthoringButtonWriter(IWhatsAppConversationLinkRepository links, IWhatsAppAssistantActionRepository actions,
    IStructuredAuthoringCreator creator, WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages,
    WhatsAppRecipientCultureResolver cultures, IPublicOrigin origin)
{
    internal async Task WriteAsync(WhatsAppChat chat, WhatsAppAssistantAction action, int position,
        WhatsAppAuthoringButtonContext context, bool moduleEnabled, DateTime nowUtc, CancellationToken ct)
    {
        if (WhatsAppAuthoringButtonPolicy.Open(action) is not { } proposal || !chat.IsWindowOpen(nowUtc)) return;
        var link = context.Sender is null ? null : await links.GetByChatAsync(chat.Id, ct);
        var latest = await actions.FindLatestProposalActionIdAsync(chat.Id, ct);
        var outcome = WhatsAppAuthoringButtonPolicy.Decide(action, proposal, position, latest, context.WasAssistant && moduleEnabled, chat,
            context.Sender, link);
        if (outcome == WhatsAppAuthoringButtonOutcome.Ignore || await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return;

        var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
        var text = await TextAsync(outcome, action, position, context.Sender, proposal, culture, ct);
        if (text is null) return;
        var outboxId = replies.IssueAssistant(chat, window.Value, text, buttons: null, tracked: false);
        await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, outboxId, null, nowUtc, ct);
    }

    private async Task<string?> TextAsync(WhatsAppAuthoringButtonOutcome outcome, WhatsAppAssistantAction action,
        int position, WhatsAppAuthoringSender? sender, StructuredAuthoringProposal proposal, string culture, CancellationToken ct)
    {
        switch (outcome)
        {
            case WhatsAppAuthoringButtonOutcome.Replaced: return WhatsAppTexts.Get("Authoring.Replaced", culture);
            case WhatsAppAuthoringButtonOutcome.Manual: return WhatsAppTexts.Get("Authoring.ChatManual", culture);
            case WhatsAppAuthoringButtonOutcome.Unlinked: return WhatsAppTexts.Get("Authoring.ChatUnlinked", culture);
            case WhatsAppAuthoringButtonOutcome.Change:
                return action.TrySelectButton(position) ? WhatsAppTexts.Get("Authoring.AskChange", culture) : null;
            case WhatsAppAuthoringButtonOutcome.Create:
                if (sender is null || origin.Value is null) return WhatsAppTexts.Get("Authoring.CreateUnavailable", culture);
                var result = await creator.CreateAsync(new StructuredAuthoringCreate(sender.UserId, proposal), ct);
                if (result.IsFailure)
                {
                    var error = result.Error.Code == "Forms.Proposal.NameInUse" ? "Authoring.NameInUse" : "Authoring.CreateUnavailable";
                    return WhatsAppTexts.Get(error, culture);
                }
                if (!action.TrySelectButton(position))
                    throw new InvalidOperationException("A locked authoring action could not seal its successful button selection.");
                var kind = result.Value.Kind;
                var reviewPath = result.Value.ReviewPath;
                if (kind == StructuredAuthoringKind.Catalog && proposal.Spreadsheet is not null)
                    reviewPath = StructuredAuthoringReviewLink.WithImportSource(reviewPath, proposal);
                var url = origin.Absolute(reviewPath);
                var message = kind == StructuredAuthoringKind.Form ? "Authoring.FormCreated" : "Authoring.CatalogCreated";
                return DisplayFormatter.FormatResource(WhatsAppTexts.Get(message, culture), CultureInfo.GetCultureInfo(culture), url);
            default: return null;
        }
    }
}

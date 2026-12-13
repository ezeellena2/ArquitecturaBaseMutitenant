using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppDocumentConversationWriter(WhatsAppModulePolicy modules, WhatsAppFormActionNoticeIssuer origins,
    WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages, WhatsAppRecipientCultureResolver cultures,
    WhatsAppDocumentReplyTextBuilder replyText, IWhatsAppFlowSessionReader sessions, IWhatsAppAssistantActionRepository actions,
    TimeProvider clock) : IStructuredDocumentConversation
{
    public async Task<IStructuredDocumentReply?> LockReplyAsync(StructuredDocumentOrigin origin, CancellationToken ct)
    {
        if (!await modules.IsCurrentEnabledAsync(ct) || !await modules.IsAssistantCurrentEnabledAsync(ct) ||
            await origins.LockDocumentOriginAsync(origin, ct) is not { AssistantTeamMenuOutboxId: null } chat ||
            !await modules.IsDocumentReviewEnabledAsync(chat.TenantId, ct) ||
            await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } window) return null;

        return new ReplyWriter((message, token) => SendAsync(chat, window.Value, message, token));
    }

    private async Task SendAsync(WhatsAppChat chat, WhatsAppAssistantReplyWindow window, StructuredDocumentMessage message, CancellationToken ct)
    {
        if (message.Kind == StructuredDocumentMessageKind.DuplicateProposed && (message.RelatedDocumentId is not { } prior ||
            !await sessions.HasDeliveredDocumentOfferAsync(chat.Id, prior, ct))) return;
        var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
        var text = await replyText.BuildAsync(message, culture, ct);
        if (text is null) return;
        var choices = message.Choices ?? [];
        var list = message.Kind == StructuredDocumentMessageKind.ChooseUnknown ||
            choices.Any(label => label.Length > WhatsAppOutboundMessage.MaxListButton);
        var options = Options(message.DocumentId, choices, list, culture);
        var outbox = replies.IssueAssistant(chat, window, text, list ? null : options, tracked: false,
            list ? WhatsAppTexts.Get("Document.ChooseList", culture) : null, list ? options : null);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var outbound = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, outbox, null, nowUtc, ct);
        var reason = message.Kind switch
        {
            StructuredDocumentMessageKind.ChooseRecognition => WhatsAppDocumentActionReasonKind.DocumentAskedAmbiguous,
            StructuredDocumentMessageKind.ChooseUnknown => WhatsAppDocumentActionReasonKind.DocumentAskedUnknown,
            _ => (WhatsAppDocumentActionReasonKind?)null,
        };
        if (reason is not { } asked) return;
        // La oferta posterior usa la posición 0 del documento.
        var action = WhatsAppAssistantAction.Decide(chat.Id, message.DocumentId, 1, asked.ToString(), null, null, null, nowUtc);
        action.SealDelivery(outbound.Id, outbox);
        actions.Add(action);
    }

    private static WhatsAppReplyButton[]? Options(Guid documentId, IReadOnlyList<string> choices, bool list, string culture)
    {
        if (choices.Count == 0) return null;
        var limit = list ? WhatsAppOutboundMessage.MaxListRowTitle : WhatsAppOutboundMessage.MaxListButton;
        return [.. choices.Select((label, index) => new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(documentId, index + 1),
            TextNormalizer.Truncate(label, limit)!)),
            new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(documentId, 0), WhatsAppTexts.Get("Document.Other", culture))];
    }

    private sealed class ReplyWriter(Func<StructuredDocumentMessage, CancellationToken, Task> write) : IStructuredDocumentReply
    {
        public Task SendAsync(StructuredDocumentMessage message, CancellationToken ct) => write(message, ct);
    }
}

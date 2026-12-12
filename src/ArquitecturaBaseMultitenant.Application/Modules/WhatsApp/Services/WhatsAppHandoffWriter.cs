using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal readonly record struct WhatsAppAssistantOutgoingReceipt(Guid MessageId, Guid OutboxMessageId);

internal sealed class WhatsAppHandoffWriter(IWhatsAppChatRepository chats, WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages)
{
    internal async Task<WhatsAppAssistantOutgoingReceipt?> WriteAsync(WhatsAppChat chat, WhatsAppNeedsPersonReason reason, string? text, DateTime nowUtc,
        CancellationToken ct, int? replyLimit = null)
    {
        if (chat.HandoffAttention(reason, nowUtc, replyLimit) is not { } changed) return null;
        chats.Add(changed);
        if (string.IsNullOrWhiteSpace(text) || !chat.IsWindowOpen(nowUtc) ||
            await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } prepared)
        {
            await messages.NoticeAsync(chat, ct);
            return null;
        }

        var outboxId = replies.IssueAssistant(chat, prepared.Value, text, buttons: null, tracked: false);
        var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, outboxId, null, nowUtc, ct);
        return new WhatsAppAssistantOutgoingReceipt(message.Id, outboxId);
    }
}

using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFormActionNoticeIssuer(IWhatsAppFormActionReader reader, IWhatsAppChatRepository chats,
    WhatsAppFormActionTargetResolver targets, WhatsAppFormActionPayloadBuilder payloads, IOutbox outbox, IOrganizationTurnQueue turns,
    WhatsAppLiveNoticeIssuer notices, TimeProvider clock)
{
    internal async Task<Result<StructuredActionReceipt>> IssueAsync(StructuredActionMessage message, Guid organization, CancellationToken ct)
    {
        if (await reader.FindOutboxAsync(message.Key, ct) is { } existing) return new StructuredActionReceipt(message.Key, existing);
        var chat = message.DocumentOrigin is { } origin
            ? origin.Sender == message.Recipient ? await LockDocumentOriginAsync(origin, ct) : null
            : await LockRecipientChatAsync(message.Recipient, ct);
        if (chat is null) return StructuredActionErrors.NoConversation;

        if (await reader.FindOutboxAsync(message.Key, ct) is { } concurrent) return new StructuredActionReceipt(message.Key, concurrent);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var result = await payloads.BuildAsync(message, chat, organization, nowUtc, ct);
        if (result.IsFailure) return result.Error;

        var (payload, text, expiry) = result.Value;
        var route = payload.FormNotice!;
        var outboxId = outbox.Enqueue("whatsapp", JsonSerializer.Serialize(payload), options: payload.QueueOptions(OutboxPriority.Notice, expiry));
        var saved = WhatsAppChatMessage.FormActionNotice(chat.Id, message.Key, text, outboxId, route.TemplateId,
            message.Document is not null, route.Location?.AccountId, nowUtc, message.Notice?.FormName, message.Notice?.Stalled == true);
        chats.Add(saved);
        chat.RecordNotice(nowUtc, route.Location is null ? text : null);
        // La copia a la conversación vinculada espera en el aviso; en la cola va un solo turno por organización (ADR 0080).
        if (chat.Inbox == WhatsAppInbox.Customers && route.Location is null && saved.AwaitNoticeCopy(nowUtc))
            await turns.TrySendAsync(id => new CopyWhatsAppFormActionNotices(organization, id), TimeSpan.Zero, ct);
        await notices.ChatAsync(chat, ct);
        return new StructuredActionReceipt(message.Key, outboxId, route.Location?.AccountId ?? message.Document?.LocationAccountId);
    }

    internal async Task<WhatsAppChat?> LockDocumentOriginAsync(StructuredDocumentOrigin origin, CancellationToken ct,
        bool requireAssistant = true) =>
        await chats.GetByIdForUpdateAsync(origin.ConversationId, ct) is { } chat
        && (!requireAssistant || chat.AttentionMode == WhatsAppAttentionMode.Assistant)
        && chat.ChannelId == origin.ChannelId && await targets.MatchesAsync(chat, origin.Sender, ct) ? chat : null;

    private async Task<WhatsAppChat?> LockRecipientChatAsync(StructuredRecipient recipient, CancellationToken ct) =>
        await reader.FindChatAsync(recipient, ct) is { } candidate
        && await chats.GetByIdForUpdateAsync(candidate.Id, ct) is { } chat
        && await targets.MatchesAsync(chat, recipient, ct) ? chat : null;
}

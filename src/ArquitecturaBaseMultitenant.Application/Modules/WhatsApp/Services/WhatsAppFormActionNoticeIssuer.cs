using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFormActionNoticeIssuer(IWhatsAppFormActionReader reader, IWhatsAppChatRepository chats,
    WhatsAppFormActionTargetResolver targets, WhatsAppFormActionPayloadBuilder payloads, IOutbox outbox, IMessageQueue queue,
    WhatsAppLiveNoticeIssuer notices, TimeProvider clock)
{
    internal async Task<Result<StructuredActionReceipt>> IssueAsync(StructuredActionMessage message, Guid organization, CancellationToken ct)
    {
        if (await reader.FindOutboxAsync(message.Key, ct) is { } existing) return new StructuredActionReceipt(message.Key, existing);
        var candidate = await reader.FindChatAsync(message.Recipient, ct);
        if (candidate is null || await chats.GetByIdForUpdateAsync(candidate.Id, ct) is not { } chat
            || !await targets.MatchesAsync(chat, message.Recipient, ct)) return StructuredActionErrors.NoConversation;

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
        if (chat.Inbox == WhatsAppInbox.Customers && route.Location is null)
            await queue.SendAsync(new CopyWhatsAppFormActionNotice(organization, saved.Id), ct);
        await notices.ChatAsync(chat, ct);
        return new StructuredActionReceipt(message.Key, outboxId, route.Location?.AccountId ?? message.Document?.LocationAccountId);
    }
}

using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Conversación bloqueada y verificada dentro de la transacción de envío antes de construir la sesión (E14, §6.6).</summary>
internal sealed record WhatsAppLockedFormSend(WhatsAppChat Chat, WhatsAppVerifiedFormSend Verified, Guid SenderUserId);

/// <summary>
/// Ejecuta bajo el lock de quien atiende y de la conversación la toma del chat, la creación de <see cref="WhatsAppFlowSession"/> con el
/// vencimiento efectivo leído al mandar (270) y el encolado con <c>QueueOptions(OutboxPriority.Reply)</c> (E14, §6.6 y B8).
/// </summary>
internal sealed class WhatsAppFormIssuer(
    IWhatsAppChatRepository chats,
    IWhatsAppFlowSessionRepository sessions,
    WhatsAppAttendancePolicy attendance,
    WhatsAppFormSendPolicy sendPolicy,
    WhatsAppFlowSessionBuilder sessionBuilder,
    WhatsAppSettingsResolver settings,
    WhatsAppConversationMessageWriter messages,
    IOutbox outbox)
{
    internal async Task<Result<WhatsAppLockedFormSend>> LockAndVerifyAsync(WhatsAppInbox inbox, Guid conversationId, CancellationToken ct)
    {
        var me = sendPolicy.CurrentUserId;
        await chats.LockAssigneesAsync([me], ct);
        if (!await attendance.CanAttendAsync(me, inbox, ct))
        {
            return WhatsAppErrors.ConversationNotFound;
        }

        if (await chats.GetForUpdateAsync(conversationId, inbox, null, ct) is not { } chat)
        {
            return WhatsAppErrors.ConversationNotFound;
        }

        var verified = await sendPolicy.VerifyInsideTransactionAsync(chat, ct);
        return verified.IsFailure
            ? verified.Error
            : new WhatsAppLockedFormSend(chat, verified.Value, me);
    }

    internal Task<Result<SendWhatsAppFormResponse>> CommitAsync(
        WhatsAppLockedFormSend locked, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string? customText, CancellationToken ct) =>
        CommitAsync(locked, sendable, binding, culture, customText, replacementOf: null, ct);

    internal Task<Result<SendWhatsAppFormResponse>> ResendAsync(
        WhatsAppChat chat, WhatsAppFlowSession original, Guid sender, StructuredSendableForm sendable,
        WhatsAppFlowBindingRow binding, WhatsAppVerifiedFormSend verified, string body, CancellationToken ct) =>
        CommitAsync(new WhatsAppLockedFormSend(chat, verified, sender), sendable, binding,
            original.Culture, body, original, ct);

    internal async Task<Result<WhatsAppVerifiedFormSend>> VerifyResendAsync(
        WhatsAppChat chat, Guid originalSender, CancellationToken ct)
    {
        if (!await attendance.CanAttendAsync(originalSender, chat.Inbox, ct))
            return WhatsAppErrors.ConversationNotFound;
        return await sendPolicy.VerifyResendAsync(chat, originalSender, ct);
    }

    private async Task<Result<SendWhatsAppFormResponse>> CommitAsync(
        WhatsAppLockedFormSend locked, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string? customText, WhatsAppFlowSession? replacementOf, CancellationToken ct)
    {
        if (!string.Equals(binding.WabaId, locked.Verified.Channel.WabaId, StringComparison.Ordinal))
        {
            return WhatsAppErrors.FlowNotPublishedForNumber;
        }

        var nowUtc = sendPolicy.NowUtc;
        var effectiveHours = await settings.OrganizationFlowSessionHoursAsync(ct);
        var built = sessionBuilder.Build(
            locked.Chat,
            locked.Verified.Recipient,
            locked.SenderUserId,
            sendable,
            binding,
            locked.Verified.Channel,
            culture,
            customText,
            nowUtc,
            effectiveHours,
            locked.Verified.ReplyExpiresAtUtc);

        if (replacementOf is null)
        {
            var taken = locked.Chat.Take(locked.SenderUserId, nowUtc);
            if (taken.IsFailure) return taken.Error;
        }
        else
        {
            replacementOf.MarkReplacedBy(built.Session.Id);
        }

        sessions.Add(built.Session);
        Guid? author = replacementOf is null ? locked.SenderUserId : null;
        var discardAfterUtc = built.Outbound.ReplyExpiresAtUtc is { } windowExpiresAtUtc
            && windowExpiresAtUtc < built.Session.ExpiresAtUtc
                ? windowExpiresAtUtc
                : built.Session.ExpiresAtUtc;
        var outboxMessageId = outbox.Enqueue(
            "whatsapp",
            JsonSerializer.Serialize(built.Outbound),
            author,
            built.Outbound.QueueOptions(OutboxPriority.Reply, discardAfterUtc));

        var message = WhatsAppChatMessage.OutboundForm(
            locked.Chat.Id,
            author,
            locked.Verified.AuthorName,
            built.BodyText,
            outboxMessageId,
            built.Session.Id,
            nowUtc,
            locationRequest: built.Outbound.LocationRequest);

        if (built.Outbound.LocationRequest)
            await SaveLocationRequestAsync(locked.Chat, built, message, author, discardAfterUtc, nowUtc, ct);
        else
            await messages.SaveSentFormAsync(locked.Chat, message, built.Session.FormName, built.Session.VersionNumber,
                built.BodyText, nowUtc, ct);

        return new SendWhatsAppFormResponse(built.Session.Id, message.Id);
    }

    private async Task SaveLocationRequestAsync(WhatsAppChat chat, WhatsAppBuiltFlowSession built, WhatsAppChatMessage message,
        Guid? author, DateTime discardAfterUtc, DateTime nowUtc, CancellationToken ct)
    {
        chats.Add(message);
        chat.RecordOutbound(nowUtc, built.BodyText);
        var afterRequest = nowUtc.AddMilliseconds(1);
        if (built.LocationSkip is { } skip && discardAfterUtc > afterRequest)
            outbox.Enqueue("whatsapp", JsonSerializer.Serialize(skip), author, skip.QueueOptions(OutboxPriority.Reply, discardAfterUtc, afterRequest));
        await messages.NoticeAsync(chat, ct);
    }
}

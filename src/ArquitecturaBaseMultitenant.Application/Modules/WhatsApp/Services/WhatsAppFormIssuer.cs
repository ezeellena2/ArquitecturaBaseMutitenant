using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Conversación bloqueada y verificada dentro de la transacción de envío antes de construir la sesión (E14, §6.6).</summary>
internal sealed record WhatsAppLockedFormSend(WhatsAppChat Chat, WhatsAppVerifiedFormSend Verified, Guid? SenderUserId);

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

    internal async Task<Result<SendWhatsAppFormResponse>> CommitAsync(
        WhatsAppLockedFormSend locked, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string? customText, CancellationToken ct)
    {
        var issued = await CommitAsync(locked, sendable, binding, culture, customText, replacementOf: null, prefill: null, ct);
        return ToResponse(issued);
    }

    internal async Task<Result<SendWhatsAppFormResponse>> ResendAsync(
        WhatsAppChat chat, WhatsAppFlowSession original, Guid sender, StructuredSendableForm sendable,
        WhatsAppFlowBindingRow binding, WhatsAppVerifiedFormSend verified, string body, CancellationToken ct)
    {
        var issued = await CommitAsync(new WhatsAppLockedFormSend(chat, verified, sender), sendable, binding,
            original.Culture, body, original, prefill: null, ct);
        return ToResponse(issued);
    }

    internal Task<Result<WhatsAppAssistantFormOfferReceipt>> OfferByAssistantAsync(
        WhatsAppChat chat, WhatsAppVerifiedFormSend verified, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string body, IReadOnlyList<StructuredCapturedValue> prefill, CancellationToken ct) =>
        CommitAsync(new WhatsAppLockedFormSend(chat, verified, SenderUserId: null), sendable, binding,
            culture, body, replacementOf: null, prefill, ct);

    private static Result<SendWhatsAppFormResponse> ToResponse(Result<WhatsAppAssistantFormOfferReceipt> issued) =>
        issued.IsFailure ? issued.Error : new SendWhatsAppFormResponse(issued.Value.SessionId, issued.Value.MessageId);

    internal async Task<Result<WhatsAppVerifiedFormSend>> VerifyResendAsync(
        WhatsAppChat chat, Guid originalSender, CancellationToken ct)
    {
        if (!await attendance.CanAttendAsync(originalSender, chat.Inbox, ct))
            return WhatsAppErrors.ConversationNotFound;
        return await sendPolicy.VerifyResendAsync(chat, originalSender, ct);
    }

    private async Task<Result<WhatsAppAssistantFormOfferReceipt>> CommitAsync(
        WhatsAppLockedFormSend locked, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string? customText, WhatsAppFlowSession? replacementOf,
        IReadOnlyList<StructuredCapturedValue>? prefill, CancellationToken ct)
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
            locked.Verified.ReplyExpiresAtUtc,
            prefill);

        if (replacementOf is not null)
        {
            replacementOf.MarkReplacedBy(built.Session.Id);
        }
        else if (locked.SenderUserId is { } userId)
        {
            var taken = locked.Chat.Take(userId, nowUtc);
            if (taken.IsFailure) return taken.Error;
            if (locked.Chat.BeginManualAttention(userId, nowUtc) is { } change) chats.Add(change);
        }

        sessions.Add(built.Session);
        Guid? author = replacementOf is null ? locked.SenderUserId : null;
        var discardAfterUtc = built.Outbound.ReplyExpiresAtUtc is { } windowExpiresAtUtc
            && windowExpiresAtUtc < built.Session.ExpiresAtUtc
                ? windowExpiresAtUtc
                : built.Session.ExpiresAtUtc;
        var firstOutbound = author is null && replacementOf is null ? built.Outbound with { AssistantManaged = true } : built.Outbound;
        var outboxMessageId = outbox.Enqueue(
            "whatsapp",
            JsonSerializer.Serialize(firstOutbound),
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

        return new WhatsAppAssistantFormOfferReceipt(built.Session.Id, message.Id, outboxMessageId);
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

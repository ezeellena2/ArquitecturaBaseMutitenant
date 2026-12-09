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
    WhatsAppConversationLinkWriter links,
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
        WhatsAppLockedFormSend locked,
        StructuredSendableForm sendable,
        WhatsAppFlowBindingRow binding,
        string culture,
        string? customText,
        CancellationToken ct)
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

        var taken = locked.Chat.Take(locked.SenderUserId, nowUtc);
        if (taken.IsFailure)
        {
            return taken.Error;
        }

        sessions.Add(built.Session);
        var discardAfterUtc = built.Outbound.ReplyExpiresAtUtc is { } windowExpiresAtUtc
            && windowExpiresAtUtc < built.Session.ExpiresAtUtc
                ? windowExpiresAtUtc
                : built.Session.ExpiresAtUtc;
        var outboxMessageId = outbox.Enqueue(
            "whatsapp",
            JsonSerializer.Serialize(built.Outbound),
            locked.SenderUserId,
            built.Outbound.QueueOptions(OutboxPriority.Reply, discardAfterUtc));

        var message = WhatsAppChatMessage.OutboundForm(
            locked.Chat.Id,
            locked.SenderUserId,
            locked.Verified.AuthorName,
            built.BodyText,
            outboxMessageId,
            built.Session.Id,
            nowUtc);

        chats.Add(message);
        locked.Chat.RecordOutboundForm(nowUtc, message.Id);
        await links.CopyFormSentAsync(
            locked.Chat.Id,
            built.Session.Id,
            built.Session.FormName,
            built.Session.VersionNumber,
            built.BodyText,
            nowUtc,
            ct);

        return new SendWhatsAppFormResponse(built.Session.Id, message.Id);
    }
}

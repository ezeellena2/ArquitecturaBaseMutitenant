using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Guarda mensajes dentro de la UoW del chat, actualiza su vista y avisa a las conexiones autorizadas. Quien escribe se queda con el
/// chat, siempre por <see cref="TakeAsync"/>.
/// </summary>
internal sealed class WhatsAppConversationMessageWriter(
    IWhatsAppChatRepository chats,
    IPlatformWhatsAppChatRepository platformChats,
    WhatsAppConversationLinkWriter links,
    WhatsAppLiveNoticeIssuer liveNotices,
    WhatsAppFormActionSettlementWriter formNotices,
    WhatsAppWaitingNoticeTriggerIssuer waitingNotices)
{
    internal Task NoticeAsync(WhatsAppChatBase chat, CancellationToken ct) => liveNotices.ChatAsync(chat, ct);

    /// <summary>
    /// El chat pasa a la persona y a atención manual, y sale de la espera de su equipo. Falla sin cambiar nada si ya lo tomó otra.
    /// </summary>
    internal async Task<Result> TakeAsync(WhatsAppChatBase chat, Guid userId, DateTime nowUtc, CancellationToken ct)
    {
        var previousWaitingSinceUtc = chat.WaitingSinceUtc;
        var taken = chat.Take(userId, nowUtc);
        if (taken.IsFailure) return taken;
        if (chat is WhatsAppChat organization && organization.BeginManualAttention(userId, nowUtc) is { } change) chats.Add(change);
        await waitingNotices.ScheduleForChangeAsync(chat is PlatformWhatsAppChat, chat, chat.TeamId, previousWaitingSinceUtc, ct);
        return Result.Success();
    }

    internal async Task MarkReviewedAsync(WhatsAppChatBase chat, WhatsAppChatMessageBase message, Guid reviewerId,
        string? reviewerName, DateTime reviewedAtUtc, CancellationToken ct)
    {
        message.MarkReviewed(reviewerId, reviewerName, reviewedAtUtc);
        await formNotices.ObserveChatAsync(message, ct);
        await liveNotices.ChatAsync(chat, ct);
    }

    internal async Task<WhatsAppChatMessageBase> AddNoteAsync(WhatsAppChatBase chat, Guid authorId, string? authorName,
        string text, DateTime nowUtc, CancellationToken ct)
    {
        WhatsAppChatMessageBase message;
        if (chat is WhatsAppChat)
        {
            var note = WhatsAppChatMessage.Note(chat.Id, authorId, authorName, text, nowUtc);
            chats.Add(note);
            message = note;
        }
        else
        {
            var note = PlatformWhatsAppChatMessage.Note(chat.Id, authorId, authorName, text, nowUtc);
            platformChats.Add(note);
            message = note;
        }

        await liveNotices.ChatAsync(chat, ct);
        return message;
    }

    internal async Task<WhatsAppChatMessageBase> AddOutboundAsync(WhatsAppChatBase chat, WhatsAppChatMessageKind kind, Guid? authorId,
        string? authorName, string text, Guid outboxMessageId, Guid? templateId, DateTime nowUtc, CancellationToken ct)
    {
        if (chat is WhatsAppChat organization)
        {
            var message = WhatsAppChatMessage.Outbound(chat.Id, kind, authorId, authorName, text, outboxMessageId, templateId, nowUtc);
            chats.Add(message);
            chat.RecordOutbound(nowUtc, text);
            if (authorId is null) organization.TrackAutomaticReply(outboxMessageId);
            await links.CopyAsync(chat.Id, WhatsAppMessageDirection.Outbound, text, null, nowUtc, null, ct);
            await liveNotices.ChatAsync(chat, ct);
            return message;
        }

        var platformMessage = PlatformWhatsAppChatMessage.Outbound(chat.Id, kind, authorId, authorName, text, outboxMessageId,
            templateId, nowUtc);
        platformChats.Add(platformMessage);
        chat.RecordOutbound(nowUtc, text);
        liveNotices.Platform(chat.Id);
        return platformMessage;
    }

    /// <summary>
    /// Deja en el chat que salió una respuesta del Asistente de quien escribió. No cuenta como atendido: quien espera por otra cosa sigue
    /// esperando. El texto es el que puede leer cualquiera que atienda la bandeja, también en «Mensajes».
    /// </summary>
    internal async Task<WhatsAppChatMessage> AddPrivateReplyAsync(WhatsAppChat chat, string visibleText, Guid outboxMessageId, DateTime nowUtc,
        CancellationToken ct)
    {
        var message = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, null, null, visibleText, outboxMessageId, null, nowUtc);
        chats.Add(message);
        chat.RecordBotReply(nowUtc, visibleText);
        await links.CopyAsync(chat.Id, WhatsAppMessageDirection.Outbound, visibleText, null, nowUtc, null, ct);
        await liveNotices.ChatAsync(chat, ct);
        return message;
    }

    internal async Task<WhatsAppChatMessageBase> AddOutboundMediaAsync(WhatsAppChatBase chat, Guid authorId, string? authorName,
        string? caption, WhatsAppMediaKind kind, Guid outboxMessageId, DateTime nowUtc, CancellationToken ct)
    {
        chat.RecordOutbound(nowUtc, caption);
        if (chat is WhatsAppChat)
        {
            var message = WhatsAppChatMessage.OutboundMedia(chat.Id, authorId, authorName, caption, kind, outboxMessageId, nowUtc);
            chats.Add(message);
            await links.CopyAsync(chat.Id, WhatsAppMessageDirection.Outbound, caption, kind, nowUtc, null, ct);
            await liveNotices.ChatAsync(chat, ct);
            return message;
        }

        var platformMessage = PlatformWhatsAppChatMessage.OutboundMedia(chat.Id, authorId, authorName, caption, kind, outboxMessageId, nowUtc);
        platformChats.Add(platformMessage);
        liveNotices.Platform(chat.Id);
        return platformMessage;
    }

    internal async Task SaveSentFormAsync(WhatsAppChat chat, WhatsAppChatMessage message, string formName, int versionNumber,
        string bodyText, DateTime nowUtc, CancellationToken ct)
    {
        chats.Add(message);
        chat.RecordOutboundForm(nowUtc, message.Id);
        if (message.AuthorUserId is null && message.OutboxMessageId is { } id) chat.TrackAutomaticReply(id);
        await links.CopyFormSentAsync(chat.Id, message.FlowSessionId!.Value, formName, versionNumber, bodyText, nowUtc, ct);
        await liveNotices.ChatAsync(chat, ct);
    }
}

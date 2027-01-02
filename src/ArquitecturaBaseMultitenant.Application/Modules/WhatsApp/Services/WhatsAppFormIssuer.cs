using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Conversación bloqueada y verificada dentro de la transacción de envío antes de construir la sesión (E14, §6.6).</summary>
internal sealed record WhatsAppLockedFormSend(WhatsAppChat Chat, WhatsAppVerifiedFormSend Verified, Guid? SenderUserId)
{
    internal Guid? AssistantId { get; init; }
}

internal sealed record WhatsAppPreparedChatPrefill(WhatsAppFlowSession Original, StructuredSendableForm Form,
    WhatsAppFlowBindingRow Binding, IReadOnlyList<StructuredCapturedValue> Values, IReadOnlySet<Guid> RetainedFields,
    StructuredDocumentAttachment? Attachment, WhatsAppFlowReissue Reissue, bool LocationAdded)
{
    public override string ToString() => nameof(WhatsAppPreparedChatPrefill);
}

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
        var chat = await LockForAttendanceAsync(inbox, conversationId, ct);
        if (chat.IsFailure) return chat.Error;
        return await VerifyAttendanceLockedAsync(chat.Value, ct);
    }

    internal async Task<Result<WhatsAppLockedFormSend>> VerifyAttendanceLockedAsync(WhatsAppChat chat, CancellationToken ct)
    {
        var verified = await sendPolicy.VerifyInsideTransactionAsync(chat, ct);
        return verified.IsFailure ? verified.Error : new WhatsAppLockedFormSend(chat, verified.Value, sendPolicy.CurrentUserId);
    }

    internal async Task<Result<WhatsAppChat>> LockForAttendanceAsync(WhatsAppInbox inbox, Guid conversationId, CancellationToken ct)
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

        return chat;
    }

    internal async Task<Result<SendWhatsAppFormResponse>> CommitAsync(
        WhatsAppLockedFormSend locked, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string? customText, CancellationToken ct)
    {
        var issued = await CommitAsync(locked, sendable, binding, culture, customText, replacementOf: null, prefill: null, suggestedByRecordId: null, ct);
        return ToResponse(issued);
    }

    internal async Task<Result<SendWhatsAppFormResponse>> ResendAsync(
        WhatsAppChat chat, WhatsAppFlowSession original, Guid sender, StructuredSendableForm sendable,
        WhatsAppFlowBindingRow binding, WhatsAppVerifiedFormSend verified, string body, CancellationToken ct)
    {
        var issued = await CommitAsync(new WhatsAppLockedFormSend(chat, verified, sender), sendable, binding,
            original.Culture, body, original, prefill: null, original.SuggestedByRecordId, ct);
        return ToResponse(issued);
    }

    internal Task<Result<WhatsAppAssistantFormOfferReceipt>> OfferByAssistantAsync(
        WhatsAppChat chat, WhatsAppVerifiedFormSend verified, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string body, IReadOnlyList<StructuredCapturedValue> prefill, Guid? suggestedByRecordId, Guid? agentId, CancellationToken ct,
        StructuredDocumentOffer? document = null) =>
        CommitAsync(new WhatsAppLockedFormSend(chat, verified, SenderUserId: null) { AssistantId = agentId }, sendable, binding,
            culture, body, replacementOf: null, prefill, suggestedByRecordId, ct, document);

    internal async Task<Result<SendWhatsAppFormResponse>> OfferByOperatorAsync(WhatsAppLockedFormSend locked, StructuredSendableForm sendable,
        WhatsAppFlowBindingRow binding, string culture, string body, IReadOnlyList<StructuredCapturedValue> prefill, Guid? suggestedByRecordId,
        CancellationToken ct, StructuredDocumentOffer? document = null) =>
        ToResponse(await CommitAsync(locked, sendable, binding, culture, body, replacementOf: null, prefill, suggestedByRecordId, ct, document));

    private static Result<SendWhatsAppFormResponse> ToResponse(Result<WhatsAppAssistantFormOfferReceipt> issued) =>
        issued.IsFailure ? issued.Error : new SendWhatsAppFormResponse(issued.Value.SessionId, issued.Value.MessageId);

    internal async Task<Result<WhatsAppVerifiedFormSend>> VerifyResendAsync(
        WhatsAppChat chat, Guid originalSender, CancellationToken ct)
    {
        if (!await attendance.CanAttendAsync(originalSender, chat.Inbox, ct))
            return WhatsAppErrors.ConversationNotFound;
        return await sendPolicy.VerifyResendAsync(chat, originalSender, ct);
    }

    internal Task<Result<WhatsAppVerifiedFormSend>> VerifyChatPrefillResendAsync(WhatsAppChat chat, WhatsAppFlowSession original,
        CancellationToken ct) => original.SentByUserId is { } userId ? VerifyResendAsync(chat, userId, ct)
            : sendPolicy.VerifyAssistantOfferAsync(chat, ct, documentBatch: true);

    internal async Task<WhatsAppAssistantFormOfferReceipt?> ReissueWithChatPrefillAsync(WhatsAppLockedFormSend locked,
        WhatsAppPreparedChatPrefill prepared, CancellationToken ct)
    {
        var original = prepared.Original;
        var nowUtc = sendPolicy.NowUtc;
        var expiry = Earlier(locked.Verified.ReplyExpiresAtUtc, original.ExpiresAtUtc);
        if (expiry <= nowUtc) return null;

        var body = WhatsAppTexts.Get("Flow.AssistantOffer", original.Culture).Replace("{0}", original.FormName, StringComparison.Ordinal);
        var built = sessionBuilder.Build(locked.Chat, locked.Verified.Recipient, original.SentByUserId, prepared.Form, prepared.Binding,
            locked.Verified.Channel, original.Culture, body, nowUtc, effectiveSessionHours: 1, expiry, prepared.Values, original.SourceRef,
            prepared.Attachment, prepared.Reissue);
        var included = built.AcceptedPrefill.Select(value => value.FieldId).ToHashSet();
        if (!prepared.RetainedFields.IsSubsetOf(included) || !prepared.LocationAdded && included.Count == prepared.RetainedFields.Count
            || original.OfferHash != built.Session.OfferHash)
            return null;

        if (original.SentByAgentId is { } assistant) built.Session.AttributeToAssistant(assistant);
        if (original.SuggestedByRecordId is { } suggestion) built.Session.SealSuggestionSource(suggestion);
        built = WithChatPrefillNote(built, prepared);
        var receipt = await SaveAsync(locked, built, author: null, assistantManaged: original.SentByAssistant, nowUtc, ct);
        original.SupersedeAfterChatPrefill(built.Session.Id);
        return receipt;
    }

    private static WhatsAppBuiltFlowSession WithChatPrefillNote(WhatsAppBuiltFlowSession built, WhatsAppPreparedChatPrefill prepared)
    {
        var fields = built.AcceptedPrefill.Where(value => !prepared.RetainedFields.Contains(value.FieldId)).Select(value => value.FieldId).ToHashSet();
        var labels = prepared.Form.Version.Questions
            .Where(question => fields.Contains(question.FieldId) || prepared.LocationAdded && question.Type == StructuredQuestionType.Location)
            .Select(question => question.Label);
        var culture = CultureInfo.GetCultureInfo(prepared.Original.Culture);
        var text = DisplayFormatter.FormatResource(WhatsAppTexts.Get("Flow.ChatPrefillOffer", culture.Name), culture,
            string.Join(", ", labels), built.BodyText);
        var body = TextNormalizer.Truncate(text, WhatsAppTextLimits.FlowMessageBody) ?? built.BodyText;
        return built with { BodyText = body, Outbound = built.Outbound with { Body = body } };
    }

    private async Task<Result<WhatsAppAssistantFormOfferReceipt>> CommitAsync(
        WhatsAppLockedFormSend locked, StructuredSendableForm sendable, WhatsAppFlowBindingRow binding,
        string culture, string? customText, WhatsAppFlowSession? replacementOf,
        IReadOnlyList<StructuredCapturedValue>? prefill, Guid? suggestedByRecordId, CancellationToken ct,
        StructuredDocumentOffer? document = null)
    {
        if (!string.Equals(binding.WabaId, locked.Verified.Channel.WabaId, StringComparison.Ordinal)
            || document is not null && binding.Profile != WhatsAppFlowLimits.DocumentProfile)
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
            prefill, document?.Source.DocumentId, document?.Attachment);

        if (replacementOf is not null)
        {
            replacementOf.MarkReplacedBy(built.Session.Id);
        }
        else if (locked.SenderUserId is { } userId)
        {
            var taken = await messages.TakeAsync(locked.Chat, userId, nowUtc, ct);
            if (taken.IsFailure) return taken.Error;
        }

        if (locked.AssistantId is { } assistantId) built.Session.AttributeToAssistant(assistantId);
        if (suggestedByRecordId is { } source) built.Session.SealSuggestionSource(source);
        Guid? author = replacementOf is null ? locked.SenderUserId : null;
        return await SaveAsync(locked, built, author, assistantManaged: author is null && replacementOf is null, nowUtc, ct);
    }

    private async Task<WhatsAppAssistantFormOfferReceipt> SaveAsync(WhatsAppLockedFormSend locked, WhatsAppBuiltFlowSession built,
        Guid? author, bool assistantManaged, DateTime nowUtc, CancellationToken ct)
    {
        sessions.Add(built.Session);
        var discardAfterUtc = built.Outbound.ReplyExpiresAtUtc is { } windowExpiresAtUtc
            ? Earlier(windowExpiresAtUtc, built.Session.ExpiresAtUtc) : built.Session.ExpiresAtUtc;
        var firstOutbound = assistantManaged ? built.Outbound with { AssistantManaged = true } : built.Outbound;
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

    private static DateTime Earlier(DateTime first, DateTime second) => first < second ? first : second;

    private async Task SaveLocationRequestAsync(WhatsAppChat chat, WhatsAppBuiltFlowSession built, WhatsAppChatMessage message,
        Guid? author, DateTime discardAfterUtc, DateTime nowUtc, CancellationToken ct)
    {
        chats.Add(message);
        chat.RecordOutbound(nowUtc, built.BodyText);
        if (author is null && message.OutboxMessageId is { } id) chat.TrackAutomaticReply(id);
        var afterRequest = nowUtc.AddMilliseconds(1);
        if (built.LocationSkip is { } skip && discardAfterUtc > afterRequest)
            outbox.Enqueue("whatsapp", JsonSerializer.Serialize(skip), author, skip.QueueOptions(OutboxPriority.Reply, discardAfterUtc, afterRequest));
        await messages.NoticeAsync(chat, ct);
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Contexto validado bajo el lock de la conversación para emitir un formulario por WhatsApp (E14, §6.6).</summary>
internal sealed record WhatsAppVerifiedFormSend(
    WhatsAppChannel Channel,
    DateTime ReplyExpiresAtUtc,
    StructuredRecipient Recipient,
    string? AuthorName);

/// <summary>
/// Reglas comunes de disponibilidad y envío de formularios en una conversación de Clientes o Internos (E14, §6.6, 240 y B8):
/// empleado activo, conversación no tomada por otra persona, ventana de 24 h, número disponible con medio de pago y ausencia de otro
/// envío en cola o en curso (un «Sin confirmar» no bloquea).
/// </summary>
internal sealed class WhatsAppFormSendPolicy(
    IWhatsAppConversationReader conversations,
    IWhatsAppChannelReader channelReader,
    IWhatsAppChannelRepository channels,
    IActiveMemberPhoneReader activeMembers,
    ITimeZoneService zones,
    IUserDisplayNameReader names,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    internal Guid CurrentUserId => currentUser.UserId ?? throw new InvalidOperationException("An authenticated user is required.");

    internal DateTime NowUtc => clock.GetUtcNow().UtcDateTime;

    internal Task<WhatsAppConversationRow?> FindConversationAsync(WhatsAppInbox inbox, Guid conversationId, CancellationToken ct) =>
        conversations.FindAsync(inbox, conversationId, ct);

    internal async Task<Result<StructuredRecipient>> ResolveRecipientAsync(WhatsAppInbox inbox, WhatsAppConversationRow row,
        CancellationToken ct)
    {
        if (inbox == WhatsAppInbox.Internal)
        {
            var phone = PhoneNumber.Create(row.WaId);
            if (phone.IsFailure
                || await activeMembers.FindMemberUserIdAsync(phone.Value, ct) is not { } activeUserId
                || (row.MemberUserId is { } expected && activeUserId != expected))
            {
                return WhatsAppErrors.ChatNotEmployee;
            }

            return StructuredRecipient.Member(activeUserId);
        }

        return row.ContactId is { } contactId
            ? StructuredRecipient.Contact(contactId)
            : WhatsAppErrors.ConversationNotFound;
    }

    internal async Task<(Error? Blocker, StructuredRecipient? Recipient)> EvaluateForListAsync(WhatsAppInbox inbox,
        WhatsAppConversationRow row, CancellationToken ct)
    {
        var recipient = await ResolveRecipientAsync(inbox, row, ct);
        if (recipient.IsFailure)
        {
            return (recipient.Error, null);
        }

        var me = CurrentUserId;
        if (row.AssigneeUserId is { } taker && taker != me)
        {
            var takerName = (await names.FindAsync([taker], ct)).GetValueOrDefault(taker) ?? string.Empty;
            return (WhatsAppErrors.ConversationTakenByOther(takerName), recipient.Value);
        }

        var nowUtc = NowUtc;
        if (row.ChannelStatus == WhatsAppNumberStatus.Disconnected)
        {
            return (WhatsAppErrors.ConversationReadOnly, recipient.Value);
        }

        var window = row.LastInboundAtUtc + WhatsAppChatBase.Window;
        if (window is not { } expiresAtUtc || expiresAtUtc <= nowUtc)
        {
            return (WhatsAppErrors.ConversationWindowClosed, recipient.Value);
        }

        if (row.ChannelStatus == WhatsAppNumberStatus.ReconnectRequired)
        {
            return (WhatsAppErrors.ConversationReconnectRequired, recipient.Value);
        }

        if (row.ChannelStatus == WhatsAppNumberStatus.PaymentMissing)
        {
            var number = await channelReader.FindOrganizationAsync(row.ChannelId, nowUtc, ct);
            if (number is null)
            {
                return (WhatsAppErrors.ConversationReadOnly, recipient.Value);
            }

            if (number.ServiceMessagesThisMonth >= number.FreeServiceMessages)
            {
                return (WhatsAppErrors.ConversationPaymentRequired, recipient.Value);
            }
        }

        if (await conversations.ExistsPendingOutboundAsync(row.Id, ct))
        {
            return (WhatsAppErrors.ChatSendPending, recipient.Value);
        }

        return (null, recipient.Value);
    }

    internal Task<Result<WhatsAppVerifiedFormSend>> VerifyInsideTransactionAsync(WhatsAppChat chat, CancellationToken ct) =>
        VerifyAsync(chat, CurrentUserId, automatic: false, ct);

    internal Task<Result<WhatsAppVerifiedFormSend>> VerifyResendAsync(WhatsAppChat chat, Guid originalSender, CancellationToken ct) =>
        VerifyAsync(chat, originalSender, automatic: true, ct);

    internal Task<Result<WhatsAppVerifiedFormSend>> VerifyAssistantOfferAsync(WhatsAppChat chat, CancellationToken ct,
        bool documentBatch = false) =>
        chat.AttentionMode == WhatsAppAttentionMode.Assistant
            ? VerifyAsync(chat, sender: null, automatic: false, ct, documentBatch)
            : Task.FromResult(Result.Failure<WhatsAppVerifiedFormSend>(WhatsAppAttentionErrors.NotAssistantMode));

    private async Task<Result<WhatsAppVerifiedFormSend>> VerifyAsync(
        WhatsAppChat chat, Guid? sender, bool automatic, CancellationToken ct, bool documentBatch = false)
    {
        var nowUtc = NowUtc;
        if (chat.AssigneeUserId is { } taker && taker != sender)
        {
            var takerName = (await names.FindAsync([taker], ct)).GetValueOrDefault(taker) ?? string.Empty;
            return WhatsAppErrors.ConversationTakenByOther(takerName);
        }

        // Al reenviar o emitir una planilla, la cola de la persona ordena los mensajes ya registrados.
        if (!automatic && !documentBatch && await conversations.ExistsPendingOutboundAsync(chat.Id, ct))
        {
            return WhatsAppErrors.ChatSendPending;
        }

        StructuredRecipient recipient;
        if (chat.Inbox == WhatsAppInbox.Internal)
        {
            var phone = PhoneNumber.Create(chat.WaId);
            if (phone.IsFailure
                || await activeMembers.FindMemberUserIdAsync(phone.Value, ct) is not { } activeUserId
                || (chat.MemberUserId is { } expected && activeUserId != expected))
            {
                return WhatsAppErrors.ChatNotEmployee;
            }

            recipient = StructuredRecipient.Member(activeUserId);
        }
        else if (chat.CustomerId is { } contactId)
        {
            recipient = StructuredRecipient.Contact(contactId);
        }
        else
        {
            return WhatsAppErrors.ConversationNotFound;
        }

        var channel = await channels.GetAsync(chat.ChannelId, ct);
        var allowed = await WhatsAppServiceReplyPolicy.VerifyAsync(channel, chat.WindowOpenUntilUtc, nowUtc, channels, zones, ct);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var authorName = !automatic && sender is { } author
            ? (await names.FindAsync([author], ct)).GetValueOrDefault(author)
            : null;
        return new WhatsAppVerifiedFormSend(channel!, allowed.Value, recipient, authorName);
    }

    internal static string ReasonText(Error error) =>
        WhatsAppTexts.Find(error.Code) ?? error.Description;
}

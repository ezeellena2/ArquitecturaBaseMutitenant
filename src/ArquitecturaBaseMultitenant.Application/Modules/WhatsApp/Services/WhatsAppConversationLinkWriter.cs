using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Vincula una conversación de clientes con la cuenta de quien escribe y le copia los mensajes (D2, D5), dentro de la
/// transacción del lado de la organización. Solo se ofrece y se crea si el número es un teléfono verificado de una cuenta
/// activa con espacio personal; lo que entra y lo que sale solo se copian mientras el número siga verificado en esa cuenta.
/// </summary>
internal sealed class WhatsAppConversationLinkWriter(IWhatsAppConversationLinkRepository links, IUserTenantAccessReader accesses,
    ITenantSettingsReader settings, IWhatsAppChannelRepository channels, IUserLookup accounts, WhatsAppLiveNoticeIssuer liveNotices)
{
    /// <summary>Si a quien escribe se le puede ofrecer vincular esta conversación: es la dueña verificada y no está vinculada.</summary>
    internal async Task<bool> CanLinkAsync(WhatsAppChat chat, WhatsAppInboundContext context, CancellationToken ct) =>
        chat.Inbox == WhatsAppInbox.Customers && Owner(context) is { } account && await links.GetByChatAsync(chat.Id, ct) is
        { State: WhatsAppConversationLinkState.Unlinked, AccountId: var owner } && owner == account;

    internal async Task<bool> LinkAsync(WhatsAppChat chat, WhatsAppInboundContext context, DateTime nowUtc, CancellationToken ct)
    {
        if (chat.Inbox != WhatsAppInbox.Customers || Owner(context) is not { } account
            || await links.GetByChatAsync(chat.Id, ct) is not { State: WhatsAppConversationLinkState.Unlinked } link
            || link.AccountId != account) return false;
        link.Link(context.OriginalAccount!.DisplayName, nowUtc);
        liveNotices.Personal(link.AccountId, link.Id);
        return true;
    }

    /// <summary>Solo una entrada de quien tiene el número verificado puede registrar actividad o preparar su vínculo.</summary>
    internal async Task RecordInboundAsync(WhatsAppChat chat, WhatsAppInboundContext context, DateTime atUtc, bool location, CancellationToken ct)
    {
        if (Owner(context) is not { } account) return;
        var existing = await links.GetByChatAsync(chat.Id, ct);
        if (existing?.AccountId == account)
        {
            existing.RecordInbound(atUtc);
            // Los mensajes comunes avisan al copiarse. La ubicación no tiene copia personal, pero reabre la ventana.
            if (location && existing.State == WhatsAppConversationLinkState.Linked) liveNotices.Personal(account, existing.Id);
            return;
        }
        if (existing is { State: WhatsAppConversationLinkState.Linked }
            || await PersonalSpaceAsync(account, ct) is not { } personal) return;
        var organization = (await settings.FindCurrentAsync(ct))?.TenantName;
        var channel = await channels.GetAsync(chat.ChannelId, ct);
        if (string.IsNullOrWhiteSpace(organization) || channel?.DisplayNumber is not { } number) return;
        if (existing is not null) links.Remove(existing);
        var link = WhatsAppConversationLink.CreateUnlinked(personal, chat.Id, account, organization, number, atUtc);
        // Owner exige propiedad revalidada bajo bloqueo. OriginalMethod solo se entrega si también se puede iniciar sesión.
        if (chat.Inbox == WhatsAppInbox.Internal && chat.MemberUserId == account
            && context.OriginalMethodVerifiedAtUtc <= context.Message.ReceivedAtUtc
            && context.Contact is { MethodId: { } phoneId } contact && contact.Id == context.Message.ContactId
            && contact.UserId == account && contact.WaId == chat.WaId && phoneId == context.Message.OriginalMethodId)
            await links.MoveAssistantAccessAsync(link, chat, phoneId, ct);
        links.Add(link);
        liveNotices.Personal(account, link.Id);
    }

    /// <summary>Copia un mensaje que se dijo con la persona solo mientras el número del chat siga verificado en la cuenta vinculada.</summary>
    internal async Task CopyAsync(Guid chatId, WhatsAppMessageDirection direction, string? text, WhatsAppMediaKind? mediaKind, DateTime atUtc,
        Guid? senderAccountId, CancellationToken ct)
    {
        var link = direction == WhatsAppMessageDirection.Outbound
            ? await FindVerifiedOutboundLinkAsync(chatId, ct)
            : await FindVerifiedInboundLinkAsync(chatId, senderAccountId, ct);
        if (link is null) return;
        links.Add(WhatsAppLinkedMessage.Copy(link, direction, text, mediaKind, atUtc));
        link.RecordMessage(atUtc, text);
        liveNotices.Personal(link.AccountId, link.Id);
    }

    internal async Task CopyNoticeAsync(WhatsAppFormActionNoticeRow message, IWhatsAppFormActionReader records, CancellationToken ct)
    {
        if (await FindVerifiedOutboundLinkAsync(message.ChatId, ct) is not { } link || link.LinkedAtUtc > message.CreatedAtUtc
            || await records.HasLinkedCopyAsync(link.Id, message.Id, ct)) return;

        links.Add(WhatsAppLinkedMessage.CopyNotice(link, message.Id, message.Text, message.MediaKind, message.CreatedAtUtc));
        link.RecordMessage(message.CreatedAtUtc, message.Text);
        liveNotices.Personal(link.AccountId, link.Id);
    }

    /// <summary>Copia el envío de un formulario a la conversación vinculada (E14, B10 y ADR 0065).</summary>
    internal async Task CopyFormSentAsync(Guid chatId, Guid sessionId, string formName, int versionNumber, string bodyText, DateTime atUtc,
        CancellationToken ct)
    {
        if (await FindVerifiedOutboundLinkAsync(chatId, ct) is not { } link) return;
        var card = new WhatsAppChatMessageFormResponse(
            SessionId: sessionId,
            FormName: formName,
            VersionNumber: versionNumber,
            State: WhatsAppMessageFormState.Waiting,
            ErrorCode: null,
            ErrorFieldLabel: null,
            DisplayNumber: null,
            Values: null,
            CanReadValues: true);
        links.Add(WhatsAppLinkedMessage.CopyForm(
            link,
            WhatsAppMessageDirection.Outbound,
            bodyText,
            id => WhatsAppLinkedFormCard.Serialize(id, card),
            atUtc));
        link.RecordMessage(atUtc, bodyText);
        liveNotices.Personal(link.AccountId, link.Id);
    }

    /// <summary>Copia la tarjeta con las respuestas propias de la persona en «Mensajes» al completarse la captura (E14, T16, B10 y ADR 0065).</summary>
    internal async Task CopyFormReplyAsync(Guid chatId, Guid sessionId, StructuredRecordCard card, DateTime atUtc, Guid? senderAccountId,
        CancellationToken ct)
    {
        // Un Flow puede terminar en otra UoW, después de que la cuenta haya quitado su teléfono.
        if (senderAccountId is null || await FindVerifiedOutboundLinkAsync(chatId, ct) is not { } link
            || link.AccountId != senderAccountId) return;
        var savedCard = WhatsAppFormCardBuilder.ToSavedCard(sessionId, card);
        links.Add(WhatsAppLinkedMessage.CopyForm(
            link,
            WhatsAppMessageDirection.Inbound,
            text: null,
            id => WhatsAppLinkedFormCard.Serialize(id, savedCard),
            atUtc));
        link.RecordFormReply(atUtc, card.FormName);
        liveNotices.Personal(link.AccountId, link.Id);
    }

    private async Task<WhatsAppConversationLink?> FindVerifiedInboundLinkAsync(Guid chatId, Guid? senderAccountId, CancellationToken ct) =>
        await links.GetByChatAsync(chatId, ct) is { State: WhatsAppConversationLinkState.Linked } link && senderAccountId == link.AccountId ? link : null;

    private async Task<WhatsAppConversationLink?> FindVerifiedOutboundLinkAsync(Guid chatId, CancellationToken ct) =>
        await links.GetByChatAsync(chatId, ct) is { State: WhatsAppConversationLinkState.Linked } link
            && await links.FindChatWaIdAsync(chatId, ct) is { } waId
            && await accounts.FindVerifiedUserIdAsync(LoginMethodType.Phone, waId, ct) == link.AccountId
            ? link
            : null;

    /// <summary>Al quitar un teléfono, borra los vínculos de esa cuenta para ese número en su espacio personal.</summary>
    internal async Task RemoveForPhoneAsync(Guid accountId, PhoneNumber phone, CancellationToken ct)
    {
        var personal = (await accesses.ListForUserAsync(accountId, ct))
            .FirstOrDefault(access => access.Kind == TenantKind.Personal)?.TenantId;
        if (personal is { } consumerTenantId)
            await links.RemoveByAccountAndPhoneAsync(consumerTenantId, accountId, phone.Value, ct);
    }

    private static Guid? Owner(WhatsAppInboundContext context) =>
        context.Message.OriginalUserId is { } userId && context.OriginalMethodOwned
        && context.OriginalAccount is { Status: UserStatus.Active, IsPlatformOperator: false } account && account.Id == userId ? userId : null;

    private async Task<Guid?> PersonalSpaceAsync(Guid accountId, CancellationToken ct) =>
        (await accesses.ListForUserAsync(accountId, ct)).FirstOrDefault(access => access.Kind == TenantKind.Personal
            && access.TenantStatus == TenantStatus.Active && access.MemberStatus == MemberStatus.Active)?.TenantId;
}

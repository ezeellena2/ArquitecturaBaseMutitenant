using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// La entrada a un número de la organización, dentro de su alcance y de la transacción del procesador (decisión 4 de la
/// E11): un miembro activo con ese teléfono verificado va a Internos; los demás, a Clientes con su contacto. Una entrada
/// con la ventana de 24 horas cerrada empieza otra conversación, que vuelve a pasar por el bot salvo que responda a una
/// plantilla enviada por un operador en las últimas 24 horas y alguien la siga (B11, KAN-38). La copia global se purga al
/// pasar a las tablas de la organización. Por la misma cola llegan los ecos del celular (B10) y el motivo de un envío que Meta
/// informó fallido (B5).
/// </summary>
internal sealed class WhatsAppOrganizationInboundWriter(IWhatsAppChatRepository chats, IWhatsAppCustomerRepository customers,
    IActiveMemberPhoneReader members, WhatsAppOrganizationInboundContentWriter content, WhatsAppAttentionWriter attention, WhatsAppConversationLinkWriter links,
    WhatsAppBroadcastRecipientWriter recipients, WhatsAppDeliveryStatusWriter deliveryStatuses,
    TimeProvider clock) : IWhatsAppInboundConsumer
{
    public async Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct)
    {
        if (context.Channel is not { OrganizationId: not null } channel) return;
        var message = context.Message;
        if (message.IsDeliveryStatus) { await deliveryStatuses.RecordOrganizationAsync(message, ct); return; }
        if (context.Contact is not { } contact || !message.IsEcho && message.Direction != WhatsAppMessageDirection.Inbound) return;
        if (await chats.HasInboundAsync(message.Wamid, ct)) { message.ClearPersonalData(); return; }
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var entry = await LocateAsync(channel, contact, message, nowUtc, ct);
        var previousTeamId = entry.Chat?.TeamId;
        var previousWaitingSinceUtc = entry.Chat?.WaitingSinceUtc;
        if (message.IsEcho) await ConsumeEchoAsync(channel, entry, message, ct);
        var privateInput = !message.IsEcho && await ConsumeInboundAsync(context, channel, entry, nowUtc, ct);
        var chat = entry.Chat!;
        if (!message.IsEcho)
            await links.RecordInboundAsync(chat, context, entry.OccurredAtUtc, privateInput, ct);
        if (!privateInput)
            await links.CopyAsync(chat.Id, message.Direction, entry.Text, entry.Media, entry.OccurredAtUtc,
                !message.IsEcho && context.OriginalMethodOwned ? message.OriginalUserId : null, ct);
        if (!message.IsEcho && !privateInput)
        {
            // Una difusión: la baja por su botón, por mensaje completo de baja o la respuesta del contacto (B6, KAN-52).
            // El título de una opción del asistente no es un mensaje de baja, aunque el proveedor lo devuelva como tal.
            var isUnsubscribe = entry.Customer is not null && !IsSelection(message.ReplyId) &&
                WhatsAppOptOutPolicy.IsOptOut(entry.Text, message.ReplyId);
            if (entry.Customer is not null)
                await recipients.RecordInboundAsync(entry.Customer, isUnsubscribe, entry.OccurredAtUtc, ct);
            var button = new WhatsAppAuthoringButtonContext(message.ReplyId, entry.AssistantBeforeInbound, context.AuthoringSender);
            if (!await TryButtonAsync(channel, entry, chat, button, isUnsubscribe, nowUtc, ct))
            {
                await attention.RespondAsync(context, chat, entry.Customer, entry.StartsWithBot, entry.OccurredAtUtc,
                    isUnsubscribe, entry.EnablesMenu, ct);
                if (entry.AssistantInput is { } received)
                    await attention.ScheduleAssistantAsync(channel.OrganizationId.Value, chat, received, button, nowUtc, ct);
            }
        }
        context.WaitingChange = (chat, previousTeamId, previousWaitingSinceUtc);
        message.ClearPersonalData();
    }

    private async Task<bool> TryButtonAsync(WhatsAppInboundChannel channel, Entry entry, WhatsAppChat chat, WhatsAppAuthoringButtonContext button,
        bool isUnsubscribe, DateTime nowUtc, CancellationToken ct)
    {
        if (entry.Received is { } tap && await attention.TryPersonButtonAsync(channel.OrganizationId!.Value, chat, tap, button, nowUtc, ct)) return true;
        if (entry.AssistantInput is null || isUnsubscribe) return false;
        return await attention.TryDocumentChoiceAsync(chat, channel, button, nowUtc, ct)
            || (entry.StartsWithBot || chat.AssistantTeamMenuOutboxId is not null)
            && await attention.TryAuthoringButtonAsync(chat, button, nowUtc, ct);
    }

    private async Task<bool> ConsumeInboundAsync(WhatsAppInboundContext context, WhatsAppInboundChannel channel, Entry entry, DateTime nowUtc,
        CancellationToken ct)
    {
        var message = context.Message;
        // Un contacto sin nombre toma el de su perfil una sola vez (C14 de la E12); el dato se vacía con el resto.
        if (entry.Customer is not null && message.EncryptedProfileName is { } profile)
            entry.Customer.TakeProfileName(content.Unprotect(profile)!, nowUtc);
        var chat = entry.Chat;
        var newConversation = chat is null || !chat.IsWindowOpen(entry.OccurredAtUtc);
        // Sigue con el operador solo si el chat todavía lo tiene alguien o un equipo: sin nadie, vuelve al bot (KAN-38).
        var continuesWithOperator = chat is not null && newConversation && chat.IsAttended
            && await chats.HasOperatorTemplateSinceAsync(chat.Id, entry.OccurredAtUtc - WhatsAppChatBase.Window, ct);
        // Meta puede entregar el eco de la respuesta desde el celular antes que el mensaje que responde (KAN-44): ese mensaje
        // ya está respondido. Abre la ventana, pero no vuelve a esperar ni el bot saluda encima de la respuesta; y, aunque
        // empiece otra conversación, sigue con quien la tenía (su equipo y quien la tomó), como si siguiera con el operador:
        // reiniciarla sin el bot la dejaría sin nadie. Solo cuentan los ecos, que llevan la hora de Meta, como este mensaje.
        var answeredFromPhone = chat is not null && entry.OccurredAtUtc <= chat.LastMessageAtUtc
            && await chats.HasPhoneEchoSinceAsync(chat.Id, entry.OccurredAtUtc, ct);
        entry.StartsWithBot = newConversation && !continuesWithOperator && !answeredFromPhone;
        var created = chat is null;
        chat ??= entry.Chat = Open(channel, entry, nowUtc);
        entry.AssistantBeforeInbound = chat.AttentionMode == WhatsAppAttentionMode.Assistant;
        entry.EnablesMenu = await attention.ApplyInboundAsync(chat, created, entry.StartsWithBot, entry.OccurredAtUtc, ct);
        entry.Customer?.RecordConversation(entry.OccurredAtUtc);
        chat.RecordInbound(entry.OccurredAtUtc, entry.Text, answeredFromPhone);
        var current = !answeredFromPhone && chat.LastInboundAtUtc == entry.OccurredAtUtc;
        var location = await content.RecordLocationAsync(context, chat, channel.OrganizationId!.Value, entry.OccurredAtUtc, nowUtc, current, ct);
        var contact = message.ContentType == WhatsAppMessage.ContactContentType;
        var sharedContact = contact
            ? await content.RecordContactAsync(context, chat, channel.OrganizationId.Value, entry.OccurredAtUtc, nowUtc, current, ct)
            : null;
        var received = location ?? sharedContact
            ?? WhatsAppChatMessage.Inbound(chat.Id, message.Wamid, entry.Text, entry.Media, entry.OccurredAtUtc);
        if (current)
            chat.InvalidateAssistantDraft(cancelPending: received.Kind != WhatsAppChatMessageKind.Text);
        chats.Add(received);
        // La pausa técnica consumió las 24 horas: ya no puede contestar el asistente y el chat tiene que verlo una persona.
        if (current && message.DeferredForPause == true) chat.RestoreExpiredInbound(received.Id, nowUtc);
        await content.RecordAttachmentAsync(message, received, channel.OrganizationId, ct);
        if (location is not null || contact) return true;
        entry.Received = received;
        if (current) entry.AssistantInput = received;
        return false;
    }

    /// <summary>
    /// Un eco enviado desde la app WhatsApp Business del celular en coexistencia (B10): entra al chat como mensaje saliente sin
    /// autor ni outbox, deja el chat respondido y frena el aviso de espera, sin bot, sin abrir la ventana de 24 h y sin cambiar
    /// quién lo tiene tomado ni su equipo.
    /// </summary>
    private async Task ConsumeEchoAsync(WhatsAppInboundChannel channel, Entry entry, WhatsAppMessage message, CancellationToken ct)
    {
        var chat = entry.Chat ??= Open(channel, entry, entry.OccurredAtUtc);
        var echo = WhatsAppChatMessage.FromPhone(chat.Id, message.Wamid, entry.Text, entry.Media, entry.OccurredAtUtc);
        chats.Add(echo);
        await content.RecordAttachmentAsync(message, echo, channel.OrganizationId, ct);
        chat.RecordPhoneEcho(entry.OccurredAtUtc, entry.Text);
    }

    /// <summary>
    /// Lo común de lo entrante y de un eco: la bandeja (Internos si el teléfono es de un miembro activo, si no Clientes con su
    /// contacto), el chat bajo el lock del número y del remitente, el texto y la hora, que nunca queda en el futuro.
    /// </summary>
    private async Task<Entry> LocateAsync(WhatsAppInboundChannel channel, WhatsAppContact contact, WhatsAppMessage message,
        DateTime nowUtc, CancellationToken ct)
    {
        var waId = PhoneNumber.Create(contact.WaId).Value;
        var member = await members.FindMemberUserIdAsync(waId, ct);
        await chats.LockAsync(channel.Id, waId.Value, ct);
        var chat = await chats.GetAsync(channel.Id, waId.Value, member is null ? WhatsAppInbox.Customers : WhatsAppInbox.Internal, ct);
        if (chat is not null && IsSelection(message.ReplyId))
            chat = await chats.GetByIdForUpdateAsync(chat.Id, ct);
        var customer = member is null ? await CustomerAsync(waId, nowUtc, ct) : null;
        return new Entry(waId, member, customer, chat, message.OccurredAtUtc > nowUtc ? nowUtc : message.OccurredAtUtc,
            message.ContentType is WhatsAppMessage.LocationContentType or WhatsAppMessage.ContactContentType
                ? null : content.Unprotect(message.EncryptedText), MediaKind(message.ContentType));
    }

    private static bool IsSelection(string? replyId) =>
        WhatsAppAssistantButtonPayload.TryRead(replyId, out _, out _) || WhatsAppDocumentChoicePayload.TryRead(replyId, out _, out _);

    private WhatsAppChat Open(WhatsAppInboundChannel channel, Entry entry, DateTime startedAtUtc)
    {
        var chat = entry.Customer is null ? WhatsAppChat.ForMember(channel.Id, entry.WaId, entry.Member!.Value, startedAtUtc)
            : WhatsAppChat.ForCustomer(channel.Id, entry.WaId, entry.Customer.Id, startedAtUtc);
        chats.Add(chat);
        return chat;
    }

    private sealed class Entry(PhoneNumber waId, Guid? member, WhatsAppCustomer? customer, WhatsAppChat? chat, DateTime occurredAtUtc,
        string? text, WhatsAppMediaKind? media)
    {
        public PhoneNumber WaId { get; } = waId;
        public Guid? Member { get; } = member;
        public WhatsAppCustomer? Customer { get; } = customer;
        public WhatsAppChat? Chat { get; set; } = chat;
        public DateTime OccurredAtUtc { get; } = occurredAtUtc;
        public string? Text { get; } = text;
        public WhatsAppMediaKind? Media { get; } = media;
        public bool StartsWithBot { get; set; }
        public bool AssistantBeforeInbound { get; set; }
        public bool EnablesMenu { get; set; }
        /// <summary>Lo que entró al chat, aunque otro mensaje más nuevo ya haya llegado antes.</summary>
        public WhatsAppChatMessage? Received { get; set; }
        public WhatsAppChatMessage? AssistantInput { get; set; }

        public override string ToString() => nameof(Entry);
    }

    /// <summary>
    /// El contacto con su fila bloqueada hasta el commit: una importación o la entrada del mismo contacto por otro número de la
    /// organización esperan a esta, en vez de chocar por versión. El lock de las altas se toma solo para crearlo.
    /// </summary>
    private async Task<WhatsAppCustomer> CustomerAsync(PhoneNumber waId, DateTime nowUtc, CancellationToken ct)
    {
        if (await customers.GetByWaIdForUpdateAsync(waId.Value, ct) is { } existing) return existing;
        await customers.LockAsync(ct);
        if (await customers.GetByWaIdForUpdateAsync(waId.Value, ct) is { } concurrent) return concurrent;
        var created = WhatsAppCustomer.Create(waId, nowUtc);
        customers.Add(created);
        return created;
    }

    /// <summary>El tipo que manda Meta para lo que no es texto.</summary>
    internal static WhatsAppMediaKind? MediaKind(string? contentType) => contentType switch
    {
        null => null,
        "image" => WhatsAppMediaKind.Image,
        "audio" or "voice" => WhatsAppMediaKind.Audio,
        "video" => WhatsAppMediaKind.Video,
        "document" => WhatsAppMediaKind.Document,
        "sticker" => WhatsAppMediaKind.Sticker,
        "location" => WhatsAppMediaKind.Location,
        _ => WhatsAppMediaKind.Other,
    };
}

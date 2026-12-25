using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Asienta en la conversación la respuesta de un formulario, dentro de la UoW que la reclama o la agota: el mensaje entrante, su
/// cliente, el aviso a las conexiones abiertas y, si queda esperando a una persona, la señal de «Chats esperando».
/// </summary>
internal sealed class WhatsAppFlowReplyChatWriter(
    IWhatsAppChatRepository chats,
    IWhatsAppCustomerRepository customers,
    IActiveMemberPhoneReader members,
    IPayloadProtector protector,
    WhatsAppLiveNoticeIssuer liveNotices,
    WhatsAppWaitingNoticeTriggerIssuer waitingNotices)
{
    /// <summary>La respuesta de una sesión reconocida, con su cliente si es de la bandeja de Clientes.</summary>
    internal async Task<(WhatsAppChatMessage Message, DateTime OccurredAtUtc)> AttachAsync(
        WhatsAppFlowSession session, WhatsAppChat chat, WhatsAppChatMessage? existing,
        PhoneNumber waId, WhatsAppMessage message, DateTime nowUtc, CancellationToken ct)
    {
        var effectiveOccurredAtUtc = ReplyTimestamp(message, session, chat, nowUtc);

        if (session.Inbox == WhatsAppInbox.Customers)
        {
            var customer = await EnsureCustomerAsync(waId, nowUtc, ct);
            customer.TakeProfileName(ProfileName(message), nowUtc);

            customer.RecordConversation(effectiveOccurredAtUtc);
        }

        message.ClearProfileName();

        var chatMessage = existing ?? await RecordAsync(chat, message.Wamid, session.Id, effectiveOccurredAtUtc, ct);
        session.AttachResponse(chatMessage.Id);
        await liveNotices.OrganizationAsync([chat.Id], ct);

        return (chatMessage, effectiveOccurredAtUtc);
    }

    /// <summary>La respuesta que agotó sus intentos sin llegar a asentarse: entra al chat con su sesión, que quien llama rechaza.</summary>
    internal Task<WhatsAppChatMessage> RecordExhaustedAsync(WhatsAppFlowSession session, WhatsAppChat chat, WhatsAppMessage message,
        DateTime nowUtc, CancellationToken ct) =>
        RecordAsync(chat, message.Wamid, session.Id, ReplyTimestamp(message, session, chat, nowUtc), ct);

    /// <summary>Sin una sesión que la espere, entra al chat de quien la mandó como no reconocida.</summary>
    internal async Task WriteUnrecognizedAsync(WhatsAppInboundChannel channel, PhoneNumber waId, WhatsAppMessage message,
        WhatsAppChatMessage? existing, DateTime nowUtc, CancellationToken ct)
    {
        var memberUserId = await members.FindMemberUserIdAsync(waId, ct);
        var inbox = memberUserId is null ? WhatsAppInbox.Customers : WhatsAppInbox.Internal;
        var customer = memberUserId is null ? await EnsureCustomerAsync(waId, nowUtc, ct) : null;

        customer?.TakeProfileName(ProfileName(message), nowUtc);

        message.ClearProfileName();

        var chat = await chats.GetAsync(channel.Id, waId.Value, inbox, ct);
        if (chat is null)
        {
            chat = customer is null
                ? WhatsAppChat.ForMember(channel.Id, waId, memberUserId!.Value, nowUtc)
                : WhatsAppChat.ForCustomer(channel.Id, waId, customer.Id, nowUtc);
            chats.Add(chat);
        }

        var effectiveOccurredAtUtc = AlignSameSecond(ClampToNow(message, nowUtc), chat.LastMessageAtUtc);
        customer?.RecordConversation(effectiveOccurredAtUtc);
        if (existing is null)
        {
            await RecordAsync(chat, message.Wamid, flowSessionId: null, effectiveOccurredAtUtc, ct);
            liveNotices.Inbound(chat, channel);
        }
    }

    private async Task<WhatsAppChatMessage> RecordAsync(WhatsAppChat chat, string wamid, Guid? flowSessionId, DateTime occurredAtUtc,
        CancellationToken ct)
    {
        var previousWaitingSinceUtc = chat.WaitingSinceUtc;
        var received = WhatsAppChatMessage.InboundForm(chat.Id, wamid, flowSessionId, occurredAtUtc);
        chats.Add(received);
        chat.RecordInboundForm(occurredAtUtc, received.Id);
        await waitingNotices.ScheduleForChangeAsync(platform: false, chat, chat.TeamId, previousWaitingSinceUtc, ct);
        return received;
    }

    /// <summary>
    /// El nombre del perfil que llegó con la respuesta. El que el anillo ya no abre se toma como ausente (ADR 0065 §6): si no, la
    /// transacción caería en cada reintento y, al agotarlos, la respuesta se perdería sin dejar nada en el chat.
    /// </summary>
    private string? ProfileName(WhatsAppMessage message) =>
        message.EncryptedProfileName is { } encryptedProfile ? protector.TryUnprotect(encryptedProfile) : null;

    /// <summary>
    /// Meta entrega <c>timestamp</c> truncado a segundos enteros: una respuesta a una sesión no puede quedar fechada antes de su envío ni,
    /// dentro del mismo segundo entero, detrás del último mensaje ya asentado en el chat.
    /// </summary>
    private static DateTime ReplyTimestamp(WhatsAppMessage message, WhatsAppFlowSession session, WhatsAppChat chat, DateTime nowUtc)
    {
        var occurredAtUtc = ClampToNow(message, nowUtc);
        return AlignSameSecond(occurredAtUtc < session.SentAtUtc ? session.SentAtUtc : occurredAtUtc, chat.LastMessageAtUtc);
    }

    private static DateTime ClampToNow(WhatsAppMessage message, DateTime nowUtc) =>
        message.OccurredAtUtc > nowUtc ? nowUtc : message.OccurredAtUtc;

    private static DateTime AlignSameSecond(DateTime occurredAtUtc, DateTime chatLastMessageAtUtc) =>
        occurredAtUtc < chatLastMessageAtUtc && (chatLastMessageAtUtc - occurredAtUtc) < TimeSpan.FromSeconds(1)
            ? chatLastMessageAtUtc
            : occurredAtUtc;

    private async Task<WhatsAppCustomer> EnsureCustomerAsync(PhoneNumber waId, DateTime nowUtc, CancellationToken ct)
    {
        if (await customers.GetByWaIdForUpdateAsync(waId.Value, ct) is { } existing) return existing;
        await customers.LockAsync(ct);
        if (await customers.GetByWaIdForUpdateAsync(waId.Value, ct) is { } concurrent) return concurrent;
        var created = WhatsAppCustomer.Create(waId, nowUtc);
        customers.Add(created);
        return created;
    }
}

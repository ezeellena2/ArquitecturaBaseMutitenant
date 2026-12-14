using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Conversación de la organización en una bandeja: Clientes, con su contacto, o Internos, con el miembro activo cuyo
/// teléfono verificado escribió (ADR 0038). Una por número, remitente y bandeja.
/// </summary>
public sealed partial class WhatsAppChat : WhatsAppChatBase, ITenantOwned, IGrowsWithoutBound
{
    private WhatsAppChat() { }
    public Guid TenantId { get; private set; }
    public WhatsAppInbox Inbox { get; private set; }
    public Guid? CustomerId { get; private set; }
    public Guid? MemberUserId { get; private set; }
    /// <summary>El último mensaje cuando es un formulario enviado o recibido; su resumen en la fila se deriva al leer (E14, B10).</summary>
    public Guid? LastFormMessageId { get; private set; }

    protected override bool HasLastFormMessage => LastFormMessageId is not null;

    protected override void OnNonFormMessageRecorded() => LastFormMessageId = null;

    /// <summary>Registra un formulario saliente como último mensaje de la conversación, dejando <c>LastMessagePreview</c> en <c>null</c> (E14, K1).</summary>
    public void RecordOutboundForm(DateTime nowUtc, Guid messageId)
    {
        if (messageId == Guid.Empty) throw new ArgumentException("A message is required.", nameof(messageId));
        RecordOutbound(nowUtc, preview: null);
        LastFormMessageId = messageId;
    }

    /// <summary>Registra un formulario entrante; si su fecha es la más reciente, queda como <see cref="LastFormMessageId"/> con <c>LastMessagePreview</c> en <c>null</c>.</summary>
    public void RecordInboundForm(DateTime occurredAtUtc, Guid messageId, bool answeredFromPhone = false)
    {
        if (messageId == Guid.Empty) throw new ArgumentException("A message is required.", nameof(messageId));
        var becomesLatest = occurredAtUtc >= LastMessageAtUtc;
        RecordInbound(occurredAtUtc, preview: null, answeredFromPhone);
        if (becomesLatest)
        {
            LastFormMessageId = messageId;
        }
    }

    public static WhatsAppChat ForCustomer(Guid channelId, PhoneNumber waId, Guid customerId, DateTime nowUtc)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("A customer is required.", nameof(customerId));
        var chat = new WhatsAppChat { Inbox = WhatsAppInbox.Customers, CustomerId = customerId };
        chat.Initialize(channelId, waId, nowUtc);
        return chat;
    }

    public static WhatsAppChat ForMember(Guid channelId, PhoneNumber waId, Guid memberUserId, DateTime nowUtc)
    {
        if (memberUserId == Guid.Empty) throw new ArgumentException("A member is required.", nameof(memberUserId));
        var chat = new WhatsAppChat { Inbox = WhatsAppInbox.Internal, MemberUserId = memberUserId };
        chat.Initialize(channelId, waId, nowUtc);
        return chat;
    }
}

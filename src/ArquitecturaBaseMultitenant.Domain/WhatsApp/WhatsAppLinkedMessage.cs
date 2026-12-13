using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Un mensaje de una conversación vinculada, copiado para que la persona lo lea en «Mensajes» (D5): solo lo que se dijo
/// con ella desde que vinculó, nunca notas internas ni quién de la organización escribió.
/// </summary>
public sealed class WhatsAppLinkedMessage : Entity, IConsumerBusinessShared, IGrowsWithoutBound
{
    private WhatsAppLinkedMessage() { }
    private WhatsAppLinkedMessage(Guid id) : base(id) { }

    public Guid ConsumerTenantId { get; private set; }
    public Guid BusinessTenantId { get; private set; }
    public Guid LinkId { get; private set; }
    public WhatsAppMessageDirection Direction { get; private set; }
    public string? Text { get; private set; }
    /// <summary>Tarjeta de formulario serializada y cifrada con el propósito de la copia vinculada (E14, T16 y ADR 0065).</summary>
    public string? FormCard { get; private set; }
    public WhatsAppMediaKind? MediaKind { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static WhatsAppLinkedMessage Copy(WhatsAppConversationLink link, WhatsAppMessageDirection direction, string? text,
        WhatsAppMediaKind? mediaKind, DateTime createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (createdAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(createdAtUtc));
        if (text?.Length > WhatsAppTextLimits.MessageText) throw new ArgumentException("The text is too long.", nameof(text));
        return new WhatsAppLinkedMessage
        {
            ConsumerTenantId = link.ConsumerTenantId,
            LinkId = link.Id,
            Direction = direction,
            Text = text,
            MediaKind = mediaKind,
            CreatedAtUtc = createdAtUtc,
        };
    }

    public static WhatsAppLinkedMessage CopyNotice(WhatsAppConversationLink link, Guid messageId, string? text,
        WhatsAppMediaKind? mediaKind, DateTime createdAtUtc) =>
        new(messageId)
        {
            ConsumerTenantId = link.ConsumerTenantId,
            LinkId = link.Id,
            Direction = WhatsAppMessageDirection.Outbound,
            Text = text,
            MediaKind = mediaKind,
            CreatedAtUtc = createdAtUtc,
        };

    /// <summary>Copia un formulario enviado o su respuesta propia sellando el identificador de esta fila dentro de <see cref="FormCard"/> (E14, B10 y ADR 0065).</summary>
    public static WhatsAppLinkedMessage CopyForm(WhatsAppConversationLink link, WhatsAppMessageDirection direction, string? text,
        Func<Guid, string> buildFormCard, DateTime createdAtUtc)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(buildFormCard);
        if (createdAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(createdAtUtc));
        if (text?.Length > WhatsAppTextLimits.MessageText) throw new ArgumentException("The text is too long.", nameof(text));
        var message = new WhatsAppLinkedMessage
        {
            ConsumerTenantId = link.ConsumerTenantId,
            LinkId = link.Id,
            Direction = direction,
            Text = text,
            CreatedAtUtc = createdAtUtc,
        };
        message.FormCard = buildFormCard(message.Id);
        return message;
    }

    /// <summary>La baja de la persona borra lo que ella escribió; lo que le mandó la organización queda.</summary>
    public void ReplaceConsumerCopy()
    {
        if (Direction == WhatsAppMessageDirection.Inbound)
        {
            Text = null;
            FormCard = null;
        }
    }

    /// <summary>La retención de los chats de la organización (272): la copia vence con el mensaje, en las dos direcciones.</summary>
    public void ClearText()
    {
        Text = null;
        FormCard = null;
    }
}

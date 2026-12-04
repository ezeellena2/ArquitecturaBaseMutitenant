using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

/// <summary>
/// E14 (B10, ADR 0065 y K1): el último mensaje de formulario en <see cref="WhatsAppChat"/>, el nombre del último formulario
/// respondido en <see cref="WhatsAppConversationLink"/> y la tarjeta copiada en <see cref="WhatsAppLinkedMessage"/>.
/// </summary>
public sealed class WhatsAppFormCardDomainTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Chat_tracks_latest_form_message_with_null_preview_and_clears_it_when_non_form_arrives()
    {
        var chat = WhatsAppChat.ForCustomer(Guid.NewGuid(), PhoneNumber.Create("+5491155550100").Value, Guid.NewGuid(), NowUtc);
        chat.RecordInbound(NowUtc.AddSeconds(1), "Hola");
        Assert.Equal("Hola", chat.LastMessagePreview);
        Assert.Null(chat.LastFormMessageId);

        var outboundFormId = Guid.NewGuid();
        chat.RecordOutboundForm(NowUtc.AddSeconds(5), outboundFormId);
        Assert.Equal(outboundFormId, chat.LastFormMessageId);
        Assert.Null(chat.LastMessagePreview);
        Assert.False(chat.AwaitingReply);

        // Un eco anterior al formulario enviado no pisa LastMessagePreview en null.
        chat.RecordPhoneEcho(NowUtc.AddSeconds(3), "Eco viejo");
        Assert.Null(chat.LastMessagePreview);
        Assert.Equal(outboundFormId, chat.LastFormMessageId);

        var inboundFormId = Guid.NewGuid();
        chat.RecordInboundForm(NowUtc.AddSeconds(10), inboundFormId);
        Assert.Equal(inboundFormId, chat.LastFormMessageId);
        Assert.Null(chat.LastMessagePreview);
        Assert.True(chat.AwaitingReply);

        // Un mensaje entrante anterior no desplaza al formulario más reciente.
        chat.RecordInboundForm(NowUtc.AddSeconds(8), Guid.NewGuid());
        Assert.Equal(inboundFormId, chat.LastFormMessageId);

        // Un mensaje común posterior vuelve a mostrar vista previa y limpia LastFormMessageId.
        chat.RecordOutbound(NowUtc.AddSeconds(15), "Gracias");
        Assert.Equal("Gracias", chat.LastMessagePreview);
        Assert.Null(chat.LastFormMessageId);
    }

    [Fact]
    public void Conversation_link_and_linked_message_store_and_clear_form_copy_on_retention_and_consumer_deletion()
    {
        var link = WhatsAppConversationLink.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Lucía",
            "La Clementina",
            "+5491155550300",
            NowUtc);

        link.RecordMessage(NowUtc.AddMinutes(1), "Completá el formulario «Retiro de pedido».");
        Assert.Null(link.LastFormName);
        Assert.Equal("Completá el formulario «Retiro de pedido».", link.LastMessagePreview);

        link.RecordFormReply(NowUtc.AddMinutes(2), "Retiro de pedido");
        Assert.Equal("Retiro de pedido", link.LastFormName);
        Assert.Null(link.LastMessagePreview);

        var outboundCopy = WhatsAppLinkedMessage.CopyForm(
            link,
            WhatsAppMessageDirection.Outbound,
            "Completá el formulario «Retiro de pedido».",
            id => $"{{\"linkedMessageId\":\"{id:D}\"}}",
            NowUtc.AddMinutes(1));
        Assert.Contains(outboundCopy.Id.ToString("D"), outboundCopy.FormCard, StringComparison.Ordinal);

        var inboundCopy = WhatsAppLinkedMessage.CopyForm(
            link,
            WhatsAppMessageDirection.Inbound,
            text: null,
            id => $"{{\"linkedMessageId\":\"{id:D}\"}}",
            NowUtc.AddMinutes(2));
        Assert.Contains(inboundCopy.Id.ToString("D"), inboundCopy.FormCard, StringComparison.Ordinal);

        // La baja de la persona borra su copia entrante (incluyendo FormCard y LastFormName), pero conserva el envío de la organización.
        inboundCopy.ReplaceConsumerCopy();
        outboundCopy.ReplaceConsumerCopy();
        link.ReplaceConsumerCopy();
        Assert.Null(inboundCopy.FormCard);
        Assert.NotNull(outboundCopy.FormCard);
        Assert.Null(link.LastFormName);

        // La retención de la organización vacía tanto el texto como la tarjeta en ambas direcciones y limpia el resumen del vínculo.
        link.RecordFormReply(NowUtc.AddMinutes(3), "Otro");
        link.ClearPreview();
        outboundCopy.ClearText();
        Assert.Null(link.LastFormName);
        Assert.Null(outboundCopy.Text);
        Assert.Null(outboundCopy.FormCard);
    }
}

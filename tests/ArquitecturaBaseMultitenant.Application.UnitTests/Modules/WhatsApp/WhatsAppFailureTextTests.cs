using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFailureTextTests
{
    [Fact]
    public void A_failed_message_shows_the_reason_text_in_the_reader_language_never_the_code()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
            Assert.Equal("WhatsApp no pudo entregarlo a ese número.", WhatsAppConversationResponseBuilder.FailureText("WhatsApp.Send.Undeliverable"));
            Assert.Equal("WhatsApp frenó esta promoción por su límite de mensajes comerciales por persona. Probá más adelante.",
                WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.MarketingLimit));
            Assert.Equal("No se pudo mandar por un motivo que no conocemos.", WhatsAppConversationResponseBuilder.FailureText("Http.Unexpected"));
            Assert.Equal("Venció antes de poder enviarse.", WhatsAppConversationResponseBuilder.FailureText(OutboxMessage.ExpiredCode));
            Assert.Null(WhatsAppConversationResponseBuilder.FailureText(null));
            // Una tanda de difusión que no salió guarda el código de su error y muestra su texto (KAN-45).
            Assert.Equal("Esa plantilla no sirve para difusiones: Meta la pasó a Marketing y no tiene el botón «No recibir más». Creá una plantilla de Marketing.",
                WhatsAppConversationResponseBuilder.FailureText(WhatsAppErrors.BroadcastTemplateWithoutUnsubscribeCode));
            Assert.Equal("La plantilla dejó de servir para difusiones antes de que le tocara salir. Revisala en Plantillas.",
                WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.TemplateUnavailable));
            Assert.Equal("La persona dejó de aceptar promociones antes de que saliera.",
                WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.ConsentWithdrawn));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("The person stopped accepting promotions before it was sent.",
                WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.ConsentWithdrawn));
            Assert.Equal("WhatsApp couldn't deliver it to that number.", WhatsAppConversationResponseBuilder.FailureText("WhatsApp.Send.Undeliverable"));
            Assert.Equal("Expired before it could be sent.", WhatsAppConversationResponseBuilder.FailureText(OutboxMessage.ExpiredCode));
            Assert.Equal("The template could no longer be used for broadcasts when it was this contact's turn. Check it in Templates.",
                WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.TemplateUnavailable));
            Assert.Equal("WhatsApp held back this promotion because of its marketing message limit per person. Try again later.",
                WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.MarketingLimit));
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Fact]
    public void A_failure_reported_after_whatsapp_accepted_the_message_says_so_in_both_languages()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
            Assert.Equal("WhatsApp aceptó el mensaje, pero después avisó que no lo pudo entregar por una falla temporal. Probá de nuevo en un rato.",
                WhatsAppConversationResponseBuilder.FailureText("WhatsApp.Send.FailedAfterAccepted"));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("WhatsApp accepted the message, but later reported that it couldn't deliver it because of a temporary failure. Try again in a while.",
                WhatsAppConversationResponseBuilder.FailureText("WhatsApp.Send.FailedAfterAccepted"));
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }

    [Theory]
    [InlineData(WhatsAppSendFailures.Unavailable, WhatsAppChatMessageStatus.Failed, "Lucía", true)]
    [InlineData(WhatsAppSendFailures.RateLimited, WhatsAppChatMessageStatus.Failed, "Lucía", true)]
    [InlineData(WhatsAppSendFailures.Rejected, WhatsAppChatMessageStatus.Failed, "Lucía", false)]
    [InlineData(WhatsAppSendFailures.FailedAfterAccepted, WhatsAppChatMessageStatus.Failed, "Lucía", false)]
    [InlineData(WhatsAppSendFailures.Unavailable, WhatsAppChatMessageStatus.Failed, null, false)]
    [InlineData(null, WhatsAppChatMessageStatus.Uncertain, "Lucía", false)]
    public void Only_a_persons_text_that_whatsapp_never_took_can_be_sent_again(string? code, WhatsAppChatMessageStatus status, string? author,
        bool expected)
    {
        var page = new PagedResult<WhatsAppChatMessageResponse>([new(Guid.NewGuid(), WhatsAppChatMessageKind.Text, WhatsAppMessageDirection.Outbound,
            author, "Hola", null, status, code, new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc))], 1, 10, 1);
        Assert.Equal(expected, WhatsAppConversationResponseBuilder.WithFailureTexts(page).Items[0].CanRetry);
    }

    [Fact]
    public void Every_send_code_has_its_own_text()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("es-AR");
            var other = WhatsAppConversationResponseBuilder.FailureText("Http.Unexpected");
            // Cada motivo (ADR 0066 §3), con su texto y sin repetirse.
            var texts = WhatsAppSendFailures.All.Select(WhatsAppConversationResponseBuilder.FailureText).ToArray();
            Assert.All(texts, text => Assert.NotEqual(other, text));
            Assert.Equal(texts.Length, texts.Distinct(StringComparer.Ordinal).Count());
            // Los del tablero (WA-Chats-Base2): «No se pudo enviar» lleva debajo uno de estos.
            Assert.Equal("Ese número no puede recibir mensajes de esta cuenta.", WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.NotAllowed));
            Assert.Equal("WhatsApp rechazó el mensaje.", WhatsAppConversationResponseBuilder.FailureText(WhatsAppSendFailures.Rejected));
            // Lo que quedó «Sin confirmar» no es un motivo de «No se pudo enviar».
            Assert.Equal(other, WhatsAppConversationResponseBuilder.FailureText("WhatsApp.Send.Uncertain"));
            var page = new PagedResult<WhatsAppChatMessageResponse>([new(Guid.NewGuid(), WhatsAppChatMessageKind.Text, WhatsAppMessageDirection.Outbound,
                "Lucía", "Hola", null, WhatsAppChatMessageStatus.Failed, WhatsAppSendFailures.Unavailable, new DateTime(2026, 10, 16, 12, 0, 0, DateTimeKind.Utc))], 1, 10, 1);
            Assert.Equal("WhatsApp no responde. Probá de nuevo en unos minutos.",
                WhatsAppConversationResponseBuilder.WithFailureTexts(page).Items[0].FailureReason);
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
}

using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppReplyPolicyTests
{
    [Theory]
    [InlineData("Visitá https://example.org")]
    [InlineData("Entrá en ejemplo.com")]
    [InlineData("Escribí a ayuda@example.com")]
    [InlineData("Llamá al +54 11 1234-5678")]
    public void Rejects_contact_details_and_links_in_generated_text(string reply) =>
        Assert.Equal(WhatsAppAssistantErrors.ReplyNotAllowed.Code, WhatsAppReplyPolicy.Check(reply, 100).Error.Code);

    [Fact]
    public void Accepts_a_short_reply_with_a_date_and_enforces_the_live_inbox_limit()
    {
        const string reply = "El turno es el 2026-12-12.";
        Assert.Equal(reply, WhatsAppReplyPolicy.Check("  " + reply + "  ", reply.Length).Value);
        Assert.Equal(WhatsAppAssistantErrors.ReplyTooLong.Code, WhatsAppReplyPolicy.Check(reply, reply.Length - 1).Error.Code);
    }
}

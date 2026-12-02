using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>KAN-52: baja de promociones por mensaje completo sin distinguir mayúsculas, acentos ni espacios de sobra.</summary>
public sealed class WhatsAppOptOutPolicyTests
{
    [Theory]
    [InlineData("STOP", true)]
    [InlineData("  stop  ", true)]
    [InlineData("STOP!", true)]
    [InlineData("Baja", true)]
    [InlineData("baja.", true)]
    [InlineData("UNSUBSCRIBE", true)]
    [InlineData("no recibir más", true)]
    [InlineData("NO   RECIBIR  MAS", true)]
    [InlineData("Stop Promotions", true)]
    [InlineData("¡Baja!", true)]
    [InlineData("¿STOP?", true)]
    [InlineData("¡¡ no recibir más !!", true)]
    [InlineData("...", false)]
    [InlineData("¡Baja de todo!", false)]
    [InlineData("Quiero darme de baja hoy", false)]
    [InlineData("stop por favor", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Recognizes_exact_opt_out_phrases_and_ignores_partial_sentences(string? text, bool expected) =>
        Assert.Equal(expected, WhatsAppOptOutPolicy.IsOptOut(text, replyId: null));

    [Fact]
    public void Recognizes_template_unsubscribe_button_payload() =>
        Assert.True(WhatsAppOptOutPolicy.IsOptOut("cualquier texto", BotButtons.Unsubscribe));
}

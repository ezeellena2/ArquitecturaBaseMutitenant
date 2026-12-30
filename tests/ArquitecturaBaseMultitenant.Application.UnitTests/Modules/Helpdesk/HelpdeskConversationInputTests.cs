using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Validation;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Los dos canales HTTP limpian el texto antes de comprobar el espacio disponible.</summary>
public sealed class HelpdeskConversationInputTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("Listo", true)]
    public void Reply_requires_a_message(string? text, bool valid)
    {
        var validator = new HelpdeskReplyRequestValidator();
        Assert.Equal(valid, validator.Validate(new HelpdeskReplyRequest(text)).IsValid);
    }

    [Fact]
    public void Confirmation_requires_a_resolution_and_an_explanation_only_to_reopen()
    {
        var validator = new HelpdeskConfirmationRequestValidator();
        var id = Guid.NewGuid();
        Assert.False(validator.Validate(new HelpdeskConfirmationRequest(true, Guid.Empty, null)).IsValid);
        Assert.False(validator.Validate(new HelpdeskConfirmationRequest(null, id, null)).IsValid);
        Assert.True(validator.Validate(new HelpdeskConfirmationRequest(true, id, null)).IsValid);
        Assert.False(validator.Validate(new HelpdeskConfirmationRequest(false, id, " ")).IsValid);
        Assert.True(validator.Validate(new HelpdeskConfirmationRequest(false, id, new string('a', 3985))).IsValid);
        Assert.False(validator.Validate(new HelpdeskConfirmationRequest(false, id, new string('a', 3986))).IsValid);
    }

    [Fact]
    public void Reply_allows_up_to_four_thousand_characters()
    {
        var validator = new HelpdeskReplyRequestValidator();
        Assert.True(validator.Validate(new HelpdeskReplyRequest(new string('a', 4000))).IsValid);
        Assert.False(validator.Validate(new HelpdeskReplyRequest(new string('a', 4001))).IsValid);
    }
}

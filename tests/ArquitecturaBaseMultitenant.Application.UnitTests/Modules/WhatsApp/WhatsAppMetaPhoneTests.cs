using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppMetaPhoneTests
{
    [Theory]
    [InlineData("5491123456789", "+5491123456789")]
    [InlineData("+5491123456789", "+5491123456789")]
    [InlineData("+54 9 11 2345-6789", "+5491123456789")]
    [InlineData("543414000000", "+543414000000")]
    public void A_number_from_Meta_keeps_only_its_digits_after_the_plus(string raw, string expected) =>
        Assert.Equal(expected, WhatsAppMetaPhone.Normalize(raw));

    [Theory]
    [InlineData("15551234567", "+15551234567")]
    [InlineData("+1 555 123 4567", "+15551234567")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("invalid", null)]
    [InlineData("1234", null)]
    public void The_channel_number_only_needs_the_E164_shape(string? raw, string? expected)
    {
        var phone = WhatsAppMetaPhone.Create(raw);

        Assert.Equal(expected, phone.IsSuccess ? phone.Value.Value : null);
    }
}

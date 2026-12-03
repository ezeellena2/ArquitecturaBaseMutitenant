using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppChannelTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Disconnect_clears_the_token_and_preserves_the_encrypted_pin_for_reconnection()
    {
        var channel = WhatsAppChannel.Connect(Guid.NewGuid(), null, "pn12345678", "waba-1",
            PhoneNumber.Create("+5491145678901").Value, "Acme", coexistence: false, hasPayment: true,
            WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", Now);
        channel.ProtectSecrets([1, 2, 3], [4, 5, 6]);

        channel.Disconnect(Now.AddMinutes(5));

        Assert.True(channel.IsDisconnected);
        Assert.Empty(channel.EncryptedToken);
        Assert.Equal([4, 5, 6], channel.EncryptedPin);
    }
}

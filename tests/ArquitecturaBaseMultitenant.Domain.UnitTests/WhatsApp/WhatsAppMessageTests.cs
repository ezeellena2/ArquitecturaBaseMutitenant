using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppMessageTests
{
    private static readonly DateTime Now = new(2026, 10, 8, 12, 0, 0, DateTimeKind.Utc);
    [Fact]
    public void Delivery_callbacks_and_outbound_messages_cannot_be_claimed_as_inbound()
    {
        var message = WhatsAppMessage.Create("number", "wamid", "delivered", WhatsAppMessageDirection.Outbound,
            WhatsAppMessageKind.Delivery, WhatsAppMessageStatus.Delivered, Now, Now);
        Assert.False(message.TryLease(Guid.NewGuid(), Now, TimeSpan.FromMinutes(1)));
    }
    [Fact]
    public void Authentication_never_retains_content() =>
        Assert.Throws<ArgumentException>(() => WhatsAppMessage.Create("number", "wamid", "sent",
            WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Authentication, WhatsAppMessageStatus.Sent,
            Now, Now, encryptedText: "ciphertext"));
    [Fact]
    public void Expired_lease_can_be_reclaimed_but_old_worker_cannot_complete()
    {
        var message = WhatsAppMessage.Create("number", "wamid", "inbound", WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, Now, Now, encryptedText: "ciphertext");
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        Assert.True(message.TryLease(first, Now, TimeSpan.FromMinutes(1)));
        Assert.False(message.TryLease(second, Now, TimeSpan.FromMinutes(1)));
        Assert.True(message.TryLease(second, Now.AddMinutes(2), TimeSpan.FromMinutes(1)));
        Assert.False(message.Complete(first, Now.AddMinutes(2)));
        Assert.True(message.Complete(second, Now.AddMinutes(2)));
        Assert.False(message.TryLease(first, Now.AddMinutes(4), TimeSpan.FromMinutes(1)));
        Assert.Equal(2, message.Attempts);
        message.ClearText(); Assert.Null(message.EncryptedText);
    }
    [Fact]
    public void Authentication_never_retains_the_profile_name() =>
        Assert.Throws<ArgumentException>(() => WhatsAppMessage.Create("number", "wamid", "inbound",
            WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Authentication, WhatsAppMessageStatus.Pending,
            Now, Now, encryptedProfileName: "ciphertext"));
    [Fact]
    public void The_purge_and_the_processing_also_clear_the_profile_name_and_flow_response()
    {
        var purged = WhatsAppMessage.Create("number", "wamid", "inbound", WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Unsupported, WhatsAppMessageStatus.Pending, Now, Now, contentType: "image",
            encryptedProfileName: "ciphertext", protectedFlowResponse: "protected-flow");
        purged.ClearText();
        Assert.Equal((null, null), (purged.EncryptedProfileName, purged.ProtectedFlowResponse));
        var processed = WhatsAppMessage.Create("number", "wamid", "inbound", WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, Now, Now, Guid.NewGuid(), encryptedText: "ciphertext",
            encryptedProfileName: "ciphertext", protectedFlowResponse: "protected-flow");
        processed.ClearPersonalData();
        Assert.Equal((null, null, null, null),
            (processed.EncryptedText, processed.EncryptedProfileName, processed.ProtectedFlowResponse, processed.ContactId));
    }
    [Fact]
    public void Phone_echo_can_be_leased_as_queued_while_delivery_callbacks_cannot()
    {
        var echo = WhatsAppMessage.Create("number", "wamid.echo", WhatsAppMessage.EchoEventType, WhatsAppMessageDirection.Outbound,
            WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, Now, Now, Guid.NewGuid(), encryptedText: "ciphertext");
        Assert.True(echo.IsEcho);
        Assert.True(echo.IsQueuedInbound);
        var lease = Guid.NewGuid();
        Assert.True(echo.TryLease(lease, Now, TimeSpan.FromMinutes(1)));
        Assert.True(echo.Complete(lease, Now));
        echo.ClearPersonalData();
        Assert.Equal((null, null), (echo.EncryptedText, echo.ContactId));

        var accepted = WhatsAppMessage.Create("number", "wamid.out", "accepted", WhatsAppMessageDirection.Outbound,
            WhatsAppMessageKind.Text, WhatsAppMessageStatus.Sent, Now, Now);
        Assert.False(accepted.IsEcho);
        Assert.False(accepted.IsQueuedInbound);
        Assert.False(accepted.TryLease(Guid.NewGuid(), Now, TimeSpan.FromMinutes(1)));
    }
}

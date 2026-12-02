using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppDeliveryConsolidationTests
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Chat_consolidates_uncertain_from_pending_without_downgrading_resolved_statuses()
    {
        var pending = PlatformWhatsAppChatMessage.Outbound(
            Guid.NewGuid(), WhatsAppChatMessageKind.Text, Guid.NewGuid(), "Ana", "Hola", Guid.NewGuid(), null, Now);
        Assert.False(pending.ApplyDelivery(WhatsAppChatMessageStatus.Uncertain, "wamid-ignore", null));
        Assert.True(pending.ConsolidateOutbox(WhatsAppChatMessageStatus.Uncertain, "wamid-1", null));
        Assert.Equal(WhatsAppChatMessageStatus.Uncertain, pending.Status);
        Assert.Equal("wamid-1", pending.Wamid);

        Assert.False(pending.ConsolidateOutbox(WhatsAppChatMessageStatus.Uncertain, null, null));

        var sent = PlatformWhatsAppChatMessage.Outbound(
            Guid.NewGuid(), WhatsAppChatMessageKind.Text, Guid.NewGuid(), "Ana", "Hola", Guid.NewGuid(), null, Now);
        Assert.True(sent.ConsolidateOutbox(WhatsAppChatMessageStatus.Sent, "wamid-2", null));
        Assert.False(sent.ConsolidateOutbox(WhatsAppChatMessageStatus.Uncertain, null, null));
        Assert.True(sent.ApplyDelivery(WhatsAppChatMessageStatus.Delivered, "wamid-2", null));
        Assert.False(sent.ConsolidateOutbox(WhatsAppChatMessageStatus.Sent, null, null));
        Assert.False(sent.ApplyDelivery(WhatsAppChatMessageStatus.Failed, null, WhatsAppSendFailures.Rejected));
        Assert.True(sent.ConsolidateOutbox(WhatsAppChatMessageStatus.Read, null, null));
        Assert.False(sent.ConsolidateOutbox(WhatsAppChatMessageStatus.Delivered, null, null));
        Assert.False(sent.ConsolidateOutbox(WhatsAppChatMessageStatus.Failed, null, WhatsAppSendFailures.Rejected));
        Assert.Equal((WhatsAppChatMessageStatus.Read, (string?)null), (sent.Status, sent.FailureReason));

        var failed = PlatformWhatsAppChatMessage.Outbound(
            Guid.NewGuid(), WhatsAppChatMessageKind.Text, Guid.NewGuid(), "Ana", "Hola", Guid.NewGuid(), null, Now);
        Assert.True(failed.ApplyDelivery(WhatsAppChatMessageStatus.Failed, null, WhatsAppSendFailures.Undeliverable));
        Assert.False(failed.ConsolidateOutbox(WhatsAppChatMessageStatus.Sent, "wamid-3", null));
        Assert.Equal((WhatsAppChatMessageStatus.Failed, WhatsAppSendFailures.Undeliverable), (failed.Status, failed.FailureReason));
    }

    [Fact]
    public void Broadcast_recipient_supports_live_delivery_reply_failure_and_precedence()
    {
        var delivered = WhatsAppBroadcastRecipient.Create(Guid.NewGuid(), Guid.NewGuid(), PhoneNumber.Create("+5491134567890").Value, Now);
        delivered.MarkSent(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.True(delivered.ApplyDelivery(WhatsAppRecipientStatus.Delivered, Now.AddMinutes(2)));
        Assert.False(delivered.ApplyDelivery(WhatsAppRecipientStatus.Delivered, Now.AddMinutes(3)));
        delivered.MarkReplied(Now.AddMinutes(4));
        Assert.Equal(WhatsAppRecipientStatus.Replied, delivered.Status);
        Assert.False(delivered.ApplyDelivery(WhatsAppRecipientStatus.Delivered, Now.AddMinutes(5)));
        Assert.False(delivered.ApplyDelivery(WhatsAppRecipientStatus.Read, Now.AddMinutes(5)));
        delivered.ApplyDeliveryFailure(WhatsAppSendFailures.Rejected, Now.AddMinutes(6));
        Assert.Equal(WhatsAppRecipientStatus.Replied, delivered.Status);

        // Un «failed» tardío, en vivo o al consolidar, no le saca a un destinatario lo que Meta ya confirmó.
        var readThenFailed = WhatsAppBroadcastRecipient.Create(Guid.NewGuid(), Guid.NewGuid(), PhoneNumber.Create("+5491134567891").Value, Now);
        readThenFailed.MarkSent(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.True(readThenFailed.ApplyDelivery(WhatsAppRecipientStatus.Delivered, Now.AddMinutes(2)));
        readThenFailed.ApplyDeliveryFailure(WhatsAppSendFailures.Undeliverable, Now.AddMinutes(3));
        Assert.False(readThenFailed.ConsolidateOutbox(WhatsAppRecipientStatus.Failed, Now.AddMinutes(3), WhatsAppSendFailures.Undeliverable));
        Assert.Equal(WhatsAppRecipientStatus.Delivered, readThenFailed.Status);
        Assert.True(readThenFailed.ApplyDelivery(WhatsAppRecipientStatus.Read, Now.AddMinutes(4)));
        readThenFailed.ApplyDeliveryFailure(WhatsAppSendFailures.Undeliverable, Now.AddMinutes(5));
        Assert.False(readThenFailed.ConsolidateOutbox(WhatsAppRecipientStatus.Failed, Now.AddMinutes(5), WhatsAppSendFailures.Undeliverable));
        Assert.Equal((WhatsAppRecipientStatus.Read, (string?)null, Now.AddMinutes(4)),
            (readThenFailed.Status, readThenFailed.FailureReason, readThenFailed.ChangedAtUtc));

        // Lo enviado, o «Sin confirmar», sí pasa a fallido con su motivo.
        var sentThenFailed = WhatsAppBroadcastRecipient.Create(Guid.NewGuid(), Guid.NewGuid(), PhoneNumber.Create("+5491134567894").Value, Now);
        sentThenFailed.MarkSent(Guid.NewGuid(), Now.AddMinutes(1));
        sentThenFailed.ApplyDeliveryFailure(WhatsAppSendFailures.Undeliverable, Now.AddMinutes(2));
        Assert.Equal((WhatsAppRecipientStatus.Failed, WhatsAppSendFailures.Undeliverable), (sentThenFailed.Status, sentThenFailed.FailureReason));
        var uncertainThenFailed = WhatsAppBroadcastRecipient.Create(Guid.NewGuid(), Guid.NewGuid(), PhoneNumber.Create("+5491134567895").Value, Now);
        uncertainThenFailed.MarkSent(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.True(uncertainThenFailed.ConsolidateOutbox(WhatsAppRecipientStatus.Uncertain, Now.AddMinutes(2)));
        uncertainThenFailed.ApplyDeliveryFailure(WhatsAppSendFailures.PaymentRequired, Now.AddMinutes(3));
        Assert.Equal((WhatsAppRecipientStatus.Failed, WhatsAppSendFailures.PaymentRequired),
            (uncertainThenFailed.Status, uncertainThenFailed.FailureReason));

        var unsubscribed = WhatsAppBroadcastRecipient.Create(Guid.NewGuid(), Guid.NewGuid(), PhoneNumber.Create("+5491134567892").Value, Now);
        unsubscribed.MarkSent(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.True(unsubscribed.ApplyDelivery(WhatsAppRecipientStatus.Read, Now.AddMinutes(2)));
        unsubscribed.MarkUnsubscribed(Now.AddMinutes(3));
        // Una entrega o una lectura que se anotan después no pisan la baja (ni la respuesta, arriba).
        Assert.False(unsubscribed.ApplyDelivery(WhatsAppRecipientStatus.Delivered, Now.AddMinutes(4)));
        Assert.False(unsubscribed.ApplyDelivery(WhatsAppRecipientStatus.Read, Now.AddMinutes(4)));
        Assert.False(unsubscribed.ConsolidateOutbox(WhatsAppRecipientStatus.Uncertain, Now.AddMinutes(4)));
        unsubscribed.ApplyDeliveryFailure(WhatsAppSendFailures.Rejected, Now.AddMinutes(5));
        Assert.Equal(WhatsAppRecipientStatus.Unsubscribed, unsubscribed.Status);

        var uncertain = WhatsAppBroadcastRecipient.Create(Guid.NewGuid(), Guid.NewGuid(), PhoneNumber.Create("+5491134567893").Value, Now);
        uncertain.MarkSent(Guid.NewGuid(), Now.AddMinutes(1));
        Assert.True(uncertain.ConsolidateOutbox(WhatsAppRecipientStatus.Uncertain, Now.AddMinutes(2)));
        Assert.Equal(WhatsAppRecipientStatus.Uncertain, uncertain.Status);
    }

    [Fact]
    public void Delivery_status_creates_queued_events_for_delivered_and_read_only()
    {
        var delivered = WhatsAppMessage.DeliveryStatus("pn-1", "wamid-1", Guid.NewGuid(), Guid.NewGuid(), WhatsAppMessageStatus.Delivered, Now, Now);
        var read = WhatsAppMessage.DeliveryStatus("pn-1", "wamid-2", Guid.NewGuid(), Guid.NewGuid(), WhatsAppMessageStatus.Read, Now, Now);

        Assert.True(delivered.IsQueuedInbound);
        Assert.True(delivered.IsDeliveryStatus);
        Assert.Equal((WhatsAppMessage.DeliveryDeliveredEventType, WhatsAppMessageStatus.Pending), (delivered.EventType, delivered.Status));
        Assert.Equal((WhatsAppMessage.DeliveryReadEventType, WhatsAppMessageStatus.Pending), (read.EventType, read.Status));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            WhatsAppMessage.DeliveryStatus("pn-1", "wamid-3", Guid.NewGuid(), Guid.NewGuid(), WhatsAppMessageStatus.Sent, Now, Now));
    }
}

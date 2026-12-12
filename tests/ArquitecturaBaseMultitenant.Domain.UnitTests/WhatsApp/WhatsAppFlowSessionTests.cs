using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppFlowSessionTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 3, 21, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Protected_reply_budget_covers_the_file_envelope_and_its_encoding()
    {
        Assert.Equal(96 * 1024, WhatsAppMessage.MaxProtectedFlowResponseBytes);
        Assert.True(WhatsAppFlowLimits.MaxResponseBytesWithFiles * 4 / 3 < WhatsAppMessage.MaxProtectedFlowResponseBytes);
    }

    [Fact]
    public void Receiving_keeps_the_bound_reply_count_and_offer_until_the_same_reply_is_settled()
    {
        var session = WhatsAppFlowSession.CreateForCustomer(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 1, Guid.NewGuid(), "Relevamiento", "es-AR", new string('a', 64),
            NowUtc, NowUtc.AddHours(1), "sealed", new string('b', 64));
        var responseId = Guid.NewGuid();

        session.BeginReceiving(responseId, 2);
        session.BeginReceiving(responseId, 2);

        Assert.Equal(WhatsAppFlowSessionState.Receiving, session.State);
        Assert.Equal(responseId, session.ResponseMessageId);
        Assert.Equal(2, session.ExpectedFileCount);
        Assert.Equal("sealed", session.ProtectedOffer);
        Assert.Throws<InvalidOperationException>(() => session.BeginReceiving(Guid.NewGuid(), 2));
        Assert.Throws<InvalidOperationException>(() => session.BeginReceiving(responseId, 1));

        session.Reject(responseId, "Forms.Record.FileRejected", "Foto");
        Assert.Null(session.ExpectedFileCount);
        Assert.Null(session.ProtectedOffer);
        Assert.Null(session.RecordNumber);
        Assert.Throws<InvalidOperationException>(() => session.BeginReceiving(responseId, 2));
    }

    [Fact]
    public void Create_for_member_and_customer_sets_expiry_redacts_to_string_and_forgets_deleted_account()
    {
        var conversationId = Guid.NewGuid();
        var memberUserId = Guid.NewGuid();
        var senderUserId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var bindingId = Guid.NewGuid();
        var tokenHash = new string('b', 64);
        var offerHash = new string('c', 64);

        var memberSession = WhatsAppFlowSession.CreateForMember(
            conversationId,
            memberUserId,
            senderUserId,
            versionId,
            versionNumber: 3,
            bindingId,
            "Visita a cliente",
            "en-US",
            tokenHash,
            NowUtc,
            NowUtc.AddHours(24),
            protectedOffer: "enc:offer",
            offerHash);

        Assert.Equal(WhatsAppInbox.Internal, memberSession.Inbox);
        Assert.Equal(memberUserId, memberSession.RecipientUserId);
        Assert.Null(memberSession.RecipientContactId);
        Assert.Equal(senderUserId, memberSession.SentByUserId);
        Assert.Equal(3, memberSession.VersionNumber);
        Assert.Equal("Visita a cliente", memberSession.FormName);
        Assert.Equal("en-US", memberSession.Culture);
        Assert.Equal(WhatsAppFlowSessionState.Pending, memberSession.State);
        Assert.Equal(NowUtc, memberSession.SentAtUtc);
        Assert.Equal(NowUtc.AddHours(24), memberSession.ExpiresAtUtc);
        Assert.Equal("enc:offer", memberSession.ProtectedOffer);
        Assert.Equal(offerHash, memberSession.OfferHash);
        Assert.Equal(nameof(WhatsAppFlowSession), memberSession.ToString());

        memberSession.ForgetUser(memberUserId);
        Assert.Null(memberSession.RecipientUserId);
        Assert.Equal(senderUserId, memberSession.SentByUserId);

        memberSession.ForgetUser(senderUserId);
        Assert.Null(memberSession.SentByUserId);

        var contactId = Guid.NewGuid();
        var customerSession = WhatsAppFlowSession.CreateForCustomer(
            conversationId,
            contactId,
            senderUserId,
            versionId,
            versionNumber: 1,
            bindingId,
            "Encuesta de entrega",
            "es-AR",
            new string('d', 64),
            NowUtc,
            NowUtc.AddHours(48),
            protectedOffer: null,
            offerHash: null);

        Assert.Equal(WhatsAppInbox.Customers, customerSession.Inbox);
        Assert.Null(customerSession.RecipientUserId);
        Assert.Equal(contactId, customerSession.RecipientContactId);
        Assert.Null(customerSession.ProtectedOffer);

        var outboxId = Guid.NewGuid();
        var message = WhatsAppChatMessage.OutboundForm(
            conversationId,
            senderUserId,
            "Lucía Fernández",
            "Completá el formulario «Encuesta de entrega».",
            outboxId,
            customerSession.Id,
            NowUtc);

        Assert.Equal(WhatsAppChatMessageKind.Form, message.Kind);
        Assert.Equal(WhatsAppMessageDirection.Outbound, message.Direction);
        Assert.Equal(WhatsAppChatMessageStatus.Pending, message.Status);
        Assert.Equal(customerSession.Id, message.FlowSessionId);
        Assert.Equal(outboxId, message.OutboxMessageId);
    }

    [Fact]
    public void A_captured_customer_prefill_can_be_forgotten_after_the_location_is_cleared()
    {
        var account = Guid.NewGuid();
        var session = WhatsAppFlowSession.CreateForCustomer(Guid.NewGuid(), Guid.NewGuid(), null,
            Guid.NewGuid(), 1, Guid.NewGuid(), "Relevamiento", "es-AR", new string('b', 64),
            NowUtc, NowUtc.AddHours(24), protectedOffer: null, offerHash: null);
        session.SetProtectedPrefill("enc:prefill");
        session.RequestLocation("enc:deferred");
        session.ResolveLocation("enc:point", account);
        session.Complete(Guid.NewGuid(), Guid.NewGuid(), "REL-000001");

        session.ClearOffer();
        Assert.Null(session.ProtectedLocation);
        Assert.Equal(account, session.LocationAccountId);
        Assert.Equal("enc:prefill", session.ProtectedPrefill);

        session.ForgetUser(account);
        Assert.Null(session.LocationAccountId);
        Assert.Null(session.ProtectedPrefill);
    }
}

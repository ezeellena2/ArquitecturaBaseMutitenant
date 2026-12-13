using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed partial class WhatsAppFormSendServiceTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task Chat_contact_reissues_the_last_open_flow_only_when_it_keeps_the_original(bool originalMissing, bool delayed, bool assistant)
    {
        var harness = new Harness();
        var older = AddSession(harness, StructuredQuestionType.ShortText, harness.NowUtc.AddMinutes(-2));
        var session = AddSession(harness, StructuredQuestionType.ShortText, harness.NowUtc.AddMinutes(-1));
        if (assistant)
        {
            harness.Sessions.Existing.Remove(session);
            session = WhatsAppFlowSession.CreateForCustomer(harness.CustomerChat.Id, harness.CustomerId, null, session.VersionId,
                session.VersionNumber, session.BindingId, session.FormName, session.Culture, new string('a', 64),
                session.SentAtUtc, session.ExpiresAtUtc, null, null);
            harness.Sessions.Existing.Add(session);
            harness.CustomerChat.ChangeAttention(WhatsAppAttentionMode.Assistant, pinned: false, changedBy: null, harness.NowUtc);
        }
        var sendable = harness.FormSource.Resendable[session.VersionId];
        var original = sendable.Version.Questions[0];
        var receiver = original with { FieldId = Guid.NewGuid(), Label = "Recibió" };
        var phone = original with { FieldId = Guid.NewGuid(), Label = "Teléfono de quien recibe" };
        var attachmentField = Guid.NewGuid();
        var documentId = Guid.NewGuid();
        var version = sendable.Version with
        {
            Questions = [original, receiver, phone, original with { FieldId = attachmentField, Type = StructuredQuestionType.Document }],
            ReadsDocuments = true,
            DocumentAttachmentFieldId = attachmentField,
            ChatPrefillFields = new Dictionary<Guid, string>
            {
                [receiver.FieldId] = StructuredChatPrefillData.ContactName,
                [phone.FieldId] = StructuredChatPrefillData.ContactPhone,
            },
        };
        harness.FormSource.Resendable[session.VersionId] = sendable with { Version = version };
        var binding = harness.Bindings.Rows.Single(row => row.Id == session.BindingId);
        harness.Bindings.Rows.Remove(binding);
        var fields = new WhatsAppFlowFieldMap(WhatsAppFlowLimits.DocumentProfile, [])
        {
            RetainedDocumentFieldId = attachmentField,
            PrefillScreens = new Dictionary<string, IReadOnlyList<Guid>>
            {
                [WhatsAppFlowLimits.ScreenId] = [original.FieldId, receiver.FieldId, phone.FieldId],
            },
        };
        harness.Bindings.Rows.Add(binding with { Profile = fields.Profile, FieldMap = JsonSerializer.Serialize(fields) });
        session.SetProtectedPrefill(harness.Protector.Protect(WhatsAppFlowLocationPayload.Write(new WhatsAppStoredPrefillValue[]
            { new(original.FieldId, "Cliente anterior") }), harness.TenantId));
        session.SealSourceDocument(documentId, attachmentField);
        harness.DocumentResendSource.Attachment = originalMissing ? null : new(documentId, attachmentField, "remito.pdf");
        var nowUtc = harness.NowUtc;
        var card = new WhatsAppSharedContact("Carlos Ibáñez", "+541143215678");
        var occurredAtUtc = delayed ? nowUtc.AddSeconds(-90) : nowUtc;
        var message = WhatsAppMessage.Create(harness.Channel.PhoneNumberId, "wamid.card", WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Unsupported, WhatsAppMessageStatus.Pending, occurredAtUtc, nowUtc,
            encryptedText: harness.Protector.Protect(WhatsAppFlowLocationPayload.Write(card), harness.TenantId),
            channelId: harness.Channel.Id, contentType: WhatsAppMessage.ContactContentType);

        await harness.PrefillWriter.RecordContactAsync(new(message, null, null, null, false),
            harness.CustomerChat, harness.TenantId, occurredAtUtc, nowUtc, Ct);

        Assert.Null(older.ReplacedBySessionId);
        if (delayed)
        {
            Assert.Null(harness.DocumentResendSource.Source);
            Assert.Null(session.ReplacedBySessionId);
            Assert.Empty(harness.Outbox.Enqueued);
            return;
        }
        var source = Assert.IsType<StructuredDocumentResendSource>(harness.DocumentResendSource.Source);
        Assert.Equal(documentId, source.DocumentId);
        Assert.Equal(session.VersionId, source.VersionId);
        Assert.Equal(harness.CustomerId, source.Recipient.ContactId);
        if (originalMissing)
        {
            Assert.Equal(WhatsAppFlowSessionState.Pending, session.State);
            Assert.Null(session.ReplacedBySessionId);
            Assert.Empty(harness.Outbox.Enqueued);
            return;
        }

        var sent = Assert.Single(harness.Sessions.Added);
        Assert.Equal(session.ExpiresAtUtc, sent.ExpiresAtUtc);
        Assert.Equal(WhatsAppFlowSessionState.Expired, session.State);
        Assert.Equal(sent.Id, session.ReplacedBySessionId);
        Assert.Equal(documentId, sent.SourceRef);
        Assert.Equal(attachmentField, sent.SourceAttachmentFieldId);
        var outbound = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(Assert.Single(harness.Outbox.Enqueued).Payload);
        using var prefill = JsonDocument.Parse(outbound!.Flow!.DataJson!);
        Assert.False(prefill.RootElement.GetProperty("sys_doc_picker").GetBoolean());
        Assert.Equal("remito.pdf · lo mandaste por WhatsApp", prefill.RootElement.GetProperty("sys_doc_name").GetString());
        Assert.Equal(assistant, outbound.AssistantManaged);
        if (assistant)
        {
            var action = Assert.Single(harness.AssistantActions);
            Assert.Equal(sent.Id, action.TurnId);
            Assert.Equal(nameof(WhatsAppDocumentActionReasonKind.DocumentProposed), action.Kind);
            var outboundMessage = Assert.Single(harness.Chats.AddedMessages);
            Assert.Equal(action.MessageId, outboundMessage.Id);
            Assert.Equal(action.OutboxMessageId, outboundMessage.OutboxMessageId);
            Assert.True(action.MarkProviderAttempt(nowUtc));
        }
        else Assert.Empty(harness.AssistantActions);
        var captured = WhatsAppFlowPrefillPolicy.Read(sent.ProtectedPrefill, harness.Protector, harness.TenantId)
            .ToDictionary(value => value.FieldId, value => value.Value);
        Assert.Equal("Cliente anterior", captured[original.FieldId]);
        Assert.Equal(card.Name, captured[receiver.FieldId]);
        Assert.Equal(card.Phone, captured[phone.FieldId]);
    }

    [Fact]
    public async Task An_unsolicited_point_fills_the_skipped_location_without_sending_another_location_request()
    {
        var harness = new Harness();
        var session = AddSession(harness, StructuredQuestionType.Location, harness.NowUtc.AddMinutes(-1));
        var form = harness.FormSource.Resendable[session.VersionId];
        var location = form.Version.Questions[0] with { Required = false };
        var text = location with { FieldId = Guid.NewGuid(), Type = StructuredQuestionType.ShortText, Label = "Observaciones" };
        harness.FormSource.Resendable[session.VersionId] = form with { Version = form.Version with { Questions = [location, text] } };
        session.SealReplacementLocation(protectedPoint: null, locationAccountId: null);
        var point = new WhatsAppSharedLocation(-34.619m, -58.412m, null, null);
        var nowUtc = harness.NowUtc;
        var message = WhatsAppMessage.Create(harness.Channel.PhoneNumberId, "wamid.point", WhatsAppMessage.InboundEventType,
            WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Unsupported, WhatsAppMessageStatus.Pending, nowUtc, nowUtc,
            encryptedText: harness.Protector.Protect(WhatsAppFlowLocationPayload.Write(point), harness.TenantId),
            channelId: harness.Channel.Id, contentType: WhatsAppMessage.LocationContentType);

        var chatMessage = await harness.LocationWriter.RecordAsync(new(message, null, null, null, false),
            harness.CustomerChat, harness.TenantId, nowUtc, nowUtc, Ct);

        var replacement = Assert.Single(harness.Sessions.Added);
        Assert.Equal(replacement.Id, chatMessage?.FlowSessionId);
        Assert.Equal(WhatsAppFlowLocationState.Received, replacement.LocationState);
        Assert.Equal(session.ExpiresAtUtc, replacement.ExpiresAtUtc);
        var saved = WhatsAppFlowLocationPayload.Read<WhatsAppCapturedLocation>(
            harness.Protector.Unprotect(replacement.ProtectedLocation!, harness.TenantId));
        Assert.Equal(point.Point(), saved?.Point);
        var outbound = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(Assert.Single(harness.Outbox.Enqueued).Payload);
        Assert.False(outbound!.LocationRequest);
        Assert.NotNull(outbound.Flow);
    }

    private sealed class FakeDocumentResendSource : IStructuredDocumentOfferSource
    {
        public StructuredDocumentResendSource? Source { get; private set; }
        public StructuredDocumentAttachment? Attachment { get; set; }

        public Task<StructuredDocumentOffer?> LockDocumentOfferAsync(StructuredDocumentOfferReference source, Guid channelId,
            Guid conversationId, CancellationToken ct) => throw new NotSupportedException();

        public Task<StructuredDocumentAttachment?> LockDocumentResendAttachmentAsync(StructuredDocumentResendSource source,
            CancellationToken ct)
        {
            Source = source;
            return Task.FromResult(Attachment);
        }
    }
}

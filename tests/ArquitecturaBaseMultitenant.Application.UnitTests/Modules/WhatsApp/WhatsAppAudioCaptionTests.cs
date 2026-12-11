using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAudioCaptionTests
{
    private static readonly DateTime AcceptedAtUtc = new(2026, 12, 9, 13, 0, 0, DateTimeKind.Utc);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(3, 30, 360, 3)]
    [InlineData(30, 5, 360, 5)]
    [InlineData(600, 600, 60, 60)]
    [InlineData(0, 60, 60, 0)]
    public async Task An_accepted_audio_queues_its_text_with_the_earliest_validity(int sealedMinutes, int metaMinutes,
        int policyMinutes, int expectedMinutes)
    {
        var (claim, audio) = Audio(sealedMinutes, metaMinutes);
        var outbox = new RecordingOutbox();
        var source = WhatsAppChatMessage.OutboundMedia(Guid.NewGuid(), Guid.NewGuid(), "Operadora", audio.FileCaption,
            WhatsAppMediaKind.Audio, claim.MessageId, AcceptedAtUtc.AddMinutes(-1));
        var messages = new List<WhatsAppChatMessage>();
        var chats = InterfaceStub.Of<IWhatsAppChatRepository>(new()
        {
            [nameof(IWhatsAppChatRepository.GetAudioForCaptionAsync)] = _ => Task.FromResult<WhatsAppChatMessage?>(source),
            [nameof(IWhatsAppChatRepository.Add)] = args => { messages.Add((WhatsAppChatMessage)args![0]!); return null; },
        });
        var issuer = new WhatsAppAudioCaptionIssuer(outbox, new FixedValidity(TimeSpan.FromMinutes(policyMinutes)), chats,
            InterfaceStub.Of<IPlatformWhatsAppChatRepository>([]));
        var receipt = OutboxDeliveryReceipt.Accepted("wamid.audio", audio.PhoneNumberId, nameof(WhatsAppMessageKind.Media));

        await issuer.EnqueueAsync(claim, JsonSerializer.Serialize(audio), receipt, AcceptedAtUtc, Ct);
        await issuer.EnqueueAsync(claim, JsonSerializer.Serialize(audio), receipt, AcceptedAtUtc, Ct);

        var sent = Assert.Single(outbox.Enqueued);
        var caption = Assert.Single(messages);
        Assert.Equal("whatsapp", sent.Channel);
        Assert.Equal(audio.OrganizationId, sent.Options.TenantId);
        Assert.Equal(claim.MessageId, sent.Options.ContinuationOf);
        Assert.Equal(audio.PhoneNumberId + "|" + audio.To, sent.Options.Destination);
        Assert.Equal(AcceptedAtUtc.AddMinutes(expectedMinutes), sent.Options.DiscardAfterUtc);
        Assert.Equal("Epígrafe", sent.Message.Body);
        Assert.Equal(WhatsAppMessageKind.Text, sent.Message.Kind);
        Assert.Null(sent.Message.FileId);
        Assert.Equal(sent.Options.DiscardAfterUtc, sent.Message.DeliveryExpiresAtUtc);
        Assert.Equal(sent.Id, caption.OutboxMessageId);
        Assert.Equal(source.ChatId, caption.ChatId);
        Assert.Equal(source.AuthorUserId, caption.AuthorUserId);
        Assert.Equal(source.AuthorName, caption.AuthorName);
        Assert.Null(source.Text);
    }

    [Fact]
    public async Task A_missing_acceptance_non_audio_or_other_organization_never_queues_the_caption()
    {
        var (claim, audio) = Audio(2, 3);
        var outbox = new RecordingOutbox();
        var issuer = new WhatsAppAudioCaptionIssuer(outbox, new FixedValidity(TimeSpan.FromHours(24)),
            InterfaceStub.Of<IWhatsAppChatRepository>([]), InterfaceStub.Of<IPlatformWhatsAppChatRepository>([]));
        var accepted = OutboxDeliveryReceipt.Accepted("wamid.audio", audio.PhoneNumberId, nameof(WhatsAppMessageKind.Media));
        var payload = JsonSerializer.Serialize(audio);

        await issuer.EnqueueAsync(claim, payload, OutboxDeliveryReceipt.Uncertain("Test.Uncertain"), AcceptedAtUtc, Ct);
        await issuer.EnqueueAsync(claim, payload, OutboxDeliveryReceipt.Rejected("Test.Rejected", retryable: false), AcceptedAtUtc, Ct);
        await issuer.EnqueueAsync(claim, JsonSerializer.Serialize(audio with { OrganizationId = Guid.NewGuid() }), accepted, AcceptedAtUtc, Ct);
        await issuer.EnqueueAsync(claim, JsonSerializer.Serialize(audio with { FileKind = WhatsAppMediaKind.Video }), accepted, AcceptedAtUtc, Ct);
        await issuer.EnqueueAsync(claim, JsonSerializer.Serialize(audio with { FileCaption = null }), accepted, AcceptedAtUtc, Ct);

        Assert.Empty(outbox.Enqueued);
    }

    [Fact]
    public void A_payload_written_before_attachments_is_still_a_text_reply()
    {
        const string legacy = """{"PhoneNumberId":"12345","To":"+5491134567890","TemplateName":"","Language":"","BodyParameters":[],"Body":"Hola","ReplyExpiresAtUtc":"2026-12-09T13:00:00Z"}""";
        var message = JsonSerializer.Deserialize<WhatsAppOutboundMessage>(legacy);
        Assert.NotNull(message);
        message.Validate();
        Assert.Equal(WhatsAppMessageKind.Text, message.Kind);
        Assert.Null(message.FileId);
        Assert.Null(message.OrganizationId);
    }

    private static (OutboxDispatchClaim, WhatsAppOutboundMessage) Audio(int sealedMinutes, int metaMinutes)
    {
        var sealedExpiryUtc = AcceptedAtUtc.AddMinutes(sealedMinutes);
        var organizationId = Guid.NewGuid();
        var claim = new OutboxDispatchClaim(Guid.NewGuid(), Guid.NewGuid(), "whatsapp", "encrypted", sealedExpiryUtc, organizationId);
        var audio = new WhatsAppOutboundMessage("12345", "+5491134567890", "", "", [],
            ChannelId: Guid.NewGuid(), OrganizationId: organizationId, FileId: Guid.NewGuid(),
            FileKind: WhatsAppMediaKind.Audio, FileCaption: "Epígrafe", ReplyExpiresAtUtc: AcceptedAtUtc.AddMinutes(metaMinutes));
        return (claim, audio);
    }

    private sealed class RecordingOutbox : IOutbox
    {
        public List<(Guid Id, string Channel, WhatsAppOutboundMessage Message, OutboxEnqueueOptions Options)> Enqueued { get; } = [];

        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            var id = Guid.NewGuid();
            Enqueued.Add((id, channel, JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)!, options!));
            return id;
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FixedValidity(TimeSpan validity) : IOutboxValidityPolicy
    {
        public ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(OutboxValidityPeriods.Default with { ChatAndTemplates = validity });
    }
}

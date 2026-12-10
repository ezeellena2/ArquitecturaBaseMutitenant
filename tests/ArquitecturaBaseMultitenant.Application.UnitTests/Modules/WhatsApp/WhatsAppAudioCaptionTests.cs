using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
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
    public async Task An_accepted_audio_queues_its_text_with_the_earliest_validity(int sealedMinutes, int metaMinutes,
        int policyMinutes, int expectedMinutes)
    {
        var (claim, audio) = Audio(sealedMinutes, metaMinutes);
        var outbox = new RecordingOutbox();
        var issuer = new WhatsAppAudioCaptionIssuer(outbox, new FixedValidity(TimeSpan.FromMinutes(policyMinutes)));
        var receipt = OutboxDeliveryReceipt.Accepted("wamid.audio", audio.PhoneNumberId, nameof(WhatsAppMessageKind.Media));

        await issuer.EnqueueAsync(claim, JsonSerializer.Serialize(audio), receipt, AcceptedAtUtc, Ct);

        var sent = Assert.Single(outbox.Enqueued);
        Assert.Equal("whatsapp", sent.Channel);
        Assert.Equal(audio.OrganizationId, sent.Options.TenantId);
        Assert.Equal(audio.PhoneNumberId + "|" + audio.To, sent.Options.Destination);
        Assert.Equal(AcceptedAtUtc.AddMinutes(expectedMinutes), sent.Options.DiscardAfterUtc);
        Assert.Equal("Epígrafe", sent.Message.Body);
        Assert.Equal(WhatsAppMessageKind.Text, sent.Message.Kind);
        Assert.Null(sent.Message.FileId);
        Assert.Equal(sent.Options.DiscardAfterUtc, sent.Message.DeliveryExpiresAtUtc);
    }

    [Fact]
    public async Task A_missing_acceptance_non_audio_or_expired_audio_never_queues_the_caption()
    {
        var (claim, audio) = Audio(2, 3);
        var outbox = new RecordingOutbox();
        var issuer = new WhatsAppAudioCaptionIssuer(outbox, new FixedValidity(TimeSpan.FromHours(24)));
        var accepted = OutboxDeliveryReceipt.Accepted("wamid.audio", audio.PhoneNumberId, nameof(WhatsAppMessageKind.Media));
        var payload = JsonSerializer.Serialize(audio);

        await issuer.EnqueueAsync(claim, payload, OutboxDeliveryReceipt.Uncertain("Test.Uncertain"), AcceptedAtUtc, Ct);
        await issuer.EnqueueAsync(claim, payload, OutboxDeliveryReceipt.Rejected("Test.Rejected", retryable: false), AcceptedAtUtc, Ct);
        await issuer.EnqueueAsync(claim, payload, accepted, AcceptedAtUtc.AddMinutes(2), Ct);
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
        var claim = new OutboxDispatchClaim(Guid.NewGuid(), Guid.NewGuid(), "whatsapp", "encrypted", sealedExpiryUtc);
        var audio = new WhatsAppOutboundMessage("12345", "+5491134567890", "", "", [],
            ChannelId: Guid.NewGuid(), OrganizationId: Guid.NewGuid(), FileId: Guid.NewGuid(),
            FileKind: WhatsAppMediaKind.Audio, FileCaption: "Epígrafe", ReplyExpiresAtUtc: AcceptedAtUtc.AddMinutes(metaMinutes));
        return (claim, audio);
    }

    private sealed class RecordingOutbox : IOutbox
    {
        public List<(string Channel, WhatsAppOutboundMessage Message, OutboxEnqueueOptions Options)> Enqueued { get; } = [];

        public Guid Enqueue(string channel, string payload, Guid? userId = null, OutboxEnqueueOptions? options = null)
        {
            Enqueued.Add((channel, JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)!, options!));
            return Guid.NewGuid();
        }

        public Task<IReadOnlySet<Guid>> WithdrawAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FixedValidity(TimeSpan validity) : IOutboxValidityPolicy
    {
        public ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(OutboxValidityPeriods.Default with { ChatAndTemplates = validity });
    }
}

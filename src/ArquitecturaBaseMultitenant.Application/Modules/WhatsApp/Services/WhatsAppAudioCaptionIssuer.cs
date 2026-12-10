using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>El audio y el epígrafe se confirman por separado. Reintentar el epígrafe jamás vuelve a subir el audio.</summary>
internal sealed class WhatsAppAudioCaptionIssuer(IOutbox outbox, IOutboxValidityPolicy validity) : IOutboxAcceptanceContinuation
{
    public string Key => "whatsapp";

    public async Task EnqueueAsync(OutboxDispatchClaim claim, string originalPayload, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc,
        CancellationToken ct)
    {
        if (receipt is not { IsAccepted: true, Category: nameof(WhatsAppMessageKind.Media), ProviderMessageId.Length: > 0 }
            || claim.DiscardAfterUtc is not { } sealedExpiryUtc || sealedExpiryUtc <= acceptedAtUtc)
            return;
        if (JsonSerializer.Deserialize<WhatsAppOutboundMessage>(originalPayload) is not
            { FileKind: WhatsAppMediaKind.Audio, FileCaption: { Length: > 0 } text, ReplyExpiresAtUtc: { } metaExpiryUtc } audio)
            return;

        var capAtUtc = sealedExpiryUtc < metaExpiryUtc ? sealedExpiryUtc : metaExpiryUtc;
        if (capAtUtc <= acceptedAtUtc) return;
        var deadlineUtc = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.ChatAndTemplates, acceptedAtUtc, ct, capAtUtc: capAtUtc);
        var caption = new WhatsAppOutboundMessage(audio.PhoneNumberId, audio.To, string.Empty, string.Empty, [], Body: text,
            ChannelId: audio.ChannelId, ReplyExpiresAtUtc: metaExpiryUtc, OrganizationId: audio.OrganizationId,
            DeliveryExpiresAtUtc: deadlineUtc);
        outbox.Enqueue(Key, JsonSerializer.Serialize(caption), options: caption.QueueOptions(OutboxPriority.Reply, deadlineUtc));
    }
}

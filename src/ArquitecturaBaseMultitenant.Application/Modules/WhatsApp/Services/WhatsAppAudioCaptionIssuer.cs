using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>El audio y el epígrafe se confirman por separado. Reintentar el epígrafe jamás vuelve a subir el audio.</summary>
internal sealed class WhatsAppAudioCaptionIssuer(IOutbox outbox, IOutboxValidityPolicy validity,
    IWhatsAppChatRepository chats, IPlatformWhatsAppChatRepository platformChats) : IOutboxAcceptanceContinuation
{
    public string Key => "whatsapp";

    public async Task EnqueueAsync(OutboxDispatchClaim claim, string originalPayload, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc,
        CancellationToken ct)
    {
        if (receipt is not { IsAccepted: true, Category: nameof(WhatsAppMessageKind.Media), ProviderMessageId.Length: > 0 }
            || claim.DiscardAfterUtc is not { } sealedExpiryUtc)
            return;
        if (JsonSerializer.Deserialize<WhatsAppOutboundMessage>(originalPayload) is not
            { FileKind: WhatsAppMediaKind.Audio, FileCaption.Length: > 0, ReplyExpiresAtUtc: { } metaExpiryUtc } audio
            || audio.OrganizationId != claim.TenantId)
            return;

        var source = await ReadAudioAsync(claim, ct);
        if (source?.TakeAudioCaption() is not { Length: > 0 } text) return;

        var capAtUtc = sealedExpiryUtc < metaExpiryUtc ? sealedExpiryUtc : metaExpiryUtc;
        var deadlineUtc = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.ChatAndTemplates, acceptedAtUtc, ct, capAtUtc: capAtUtc);
        var caption = new WhatsAppOutboundMessage(audio.PhoneNumberId, audio.To, string.Empty, string.Empty, [], Body: text,
            ChannelId: audio.ChannelId, ReplyExpiresAtUtc: metaExpiryUtc, OrganizationId: audio.OrganizationId,
            DeliveryExpiresAtUtc: deadlineUtc);
        var options = caption.QueueOptions(OutboxPriority.Reply, deadlineUtc) with { ContinuationOf = claim.MessageId };
        var captionOutboxId = outbox.Enqueue(Key, JsonSerializer.Serialize(caption), options: options);
        // Va después del audio en el hilo. La lista sigue usando el resumen del adjunto, registrado al componerlo.
        var captionAtUtc = source.CreatedAtUtc.Add(TimeSpan.FromMicroseconds(1));
        if (source is WhatsAppChatMessage)
            chats.Add(WhatsAppChatMessage.Outbound(source.ChatId, WhatsAppChatMessageKind.Text, source.AuthorUserId,
                source.AuthorName, text, captionOutboxId, null, captionAtUtc));
        else
            platformChats.Add(PlatformWhatsAppChatMessage.Outbound(source.ChatId, WhatsAppChatMessageKind.Text, source.AuthorUserId,
                source.AuthorName, text, captionOutboxId, null, captionAtUtc));
    }

    private async Task<WhatsAppChatMessageBase?> ReadAudioAsync(OutboxDispatchClaim claim, CancellationToken ct) =>
        claim.TenantId is null
            ? await platformChats.GetAudioForCaptionAsync(claim.MessageId, ct)
            : await chats.GetAudioForCaptionAsync(claim.MessageId, ct);
}

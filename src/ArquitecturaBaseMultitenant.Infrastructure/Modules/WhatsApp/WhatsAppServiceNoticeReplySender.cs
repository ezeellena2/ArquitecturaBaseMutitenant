using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>El outbox resuelve el enlace en el intento vigente y usa el mismo transporte con recibo.</summary>
internal sealed class WhatsAppServiceNoticeReplySender(IWhatsAppServiceNoticeReplyBuilder builder, WhatsAppCloudClient client)
    : IChannelReceiptSender
{
    public string Key => WhatsAppServiceNoticeReply.ReplyChannel;

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken) =>
        SendWithReceiptAsync(payload, null, Guid.Empty, cancellationToken);

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, CancellationToken cancellationToken) =>
        SendWithReceiptAsync(payload, organizationId, Guid.Empty, cancellationToken);

    public async Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId,
        CancellationToken cancellationToken)
    {
        WhatsAppServiceNoticeReply? reply;
        try { reply = JsonSerializer.Deserialize<WhatsAppServiceNoticeReply>(payload); }
        catch (JsonException) { reply = null; }
        if (organizationId is not null || reply is null || await builder.BuildAsync(reply, cancellationToken) is not { } message)
            return OutboxDeliveryReceipt.Rejected("ServiceNotice.Revoked", retryable: false);
        return await client.SendAsync(message, null, messageId, cancellationToken);
    }

    public async Task SendAsync(string payload, CancellationToken cancellationToken)
    {
        var receipt = await SendWithReceiptAsync(payload, cancellationToken);
        if (!receipt.IsAccepted) throw new InvalidOperationException(receipt.SafeCode);
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed record WhatsAppLostFlowReply(Guid ChannelId, string WaId, DateTime OccurredAtUtc)
{
    public override string ToString() => nameof(WhatsAppLostFlowReply);
}

/// <summary>Valida el recibo durable y vuelve a buscar el wamid de un envío propio después de la demora.</summary>
internal sealed class WhatsAppFlowLossReceiptResolver(
    IWhatsAppMessageRepository messages,
    IWhatsAppChannelRepository channels,
    ITenantContext tenant,
    ITenantReader tenants,
    WhatsAppModulePolicy module)
{
    internal async Task<WhatsAppLostFlowReply?> FindAsync(ResendLostFlowReply message, CancellationToken ct)
    {
        if (message.TenantId is not { } organizationId || tenant.TenantId != organizationId
            || !await module.IsEnabledAsync(organizationId, ct))
            return null;

        if (await tenants.FindByIdAsync(organizationId, ct) is not { Kind: TenantKind.Business, Status: TenantStatus.Active })
            return null;

        var receipt = await messages.GetForUpdateAsync(message.ReceiptMessageId, ct);
        if (receipt is not
            {
                Kind: WhatsAppMessageKind.Delivery, Status: WhatsAppMessageStatus.Failed,
                EventType: "failed", Direction: WhatsAppMessageDirection.Outbound, ChannelId: { } channelId,
                ContactId: not null, OutboxMessageId: null
            })
            return null;

        var channel = await channels.GetActiveAsync(receipt.PhoneNumberId, ct);
        if (channel is null || channel.Id != channelId || channel.OrganizationId != organizationId) return null;

        await messages.LockStreamAsync(receipt.PhoneNumberId, receipt.Wamid, ct);
        if (await messages.GetEventAsync(receipt.PhoneNumberId, receipt.Wamid, "accepted", ct) is not null
            || await messages.GetEventAsync(receipt.PhoneNumberId, receipt.Wamid, WhatsAppMessage.EchoEventType, ct) is not null)
            return null;

        var hint = await messages.GetProcessingHintAsync(receipt.Id, ct);
        if (hint?.WaId is not { Length: > 0 } waId) return null;
        var occurredAtUtc = receipt.OccurredAtUtc < receipt.ReceivedAtUtc ? receipt.OccurredAtUtc : receipt.ReceivedAtUtc;
        return new WhatsAppLostFlowReply(channelId, waId, occurredAtUtc);
    }
}

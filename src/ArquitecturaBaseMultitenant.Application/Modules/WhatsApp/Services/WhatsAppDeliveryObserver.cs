using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppDeliveryObserver(IWhatsAppMessageRepository messages, WhatsAppChannelUsageWriter usage,
    IWhatsAppChannelCache cache, IAfterCommit afterCommit) : IOutboxDeliveryObserver
{
    public string Key => "whatsapp";
    public async Task RecordAcceptedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(receipt.ProviderMessageId) || string.IsNullOrWhiteSpace(receipt.ProviderScope)) return;
        await messages.LockStreamAsync(receipt.ProviderScope, receipt.ProviderMessageId, cancellationToken);
        if (await messages.GetEventAsync(receipt.ProviderScope, receipt.ProviderMessageId, "accepted", cancellationToken) is not null) return;
        var kind = receipt.Category switch
        {
            nameof(WhatsAppMessageKind.Authentication) => WhatsAppMessageKind.Authentication,
            nameof(WhatsAppMessageKind.Text) => WhatsAppMessageKind.Text,
            nameof(WhatsAppMessageKind.Interactive) => WhatsAppMessageKind.Interactive,
            _ => WhatsAppMessageKind.Template,
        };
        var originalUserId = await messages.GetOutboxUserIdAsync(messageId, cancellationToken);
        var message = WhatsAppMessage.Create(receipt.ProviderScope, receipt.ProviderMessageId, "accepted", WhatsAppMessageDirection.Outbound,
            kind, WhatsAppMessageStatus.Sent, acceptedAtUtc, acceptedAtUtc, outboxMessageId: messageId, originalUserId: originalUserId);
        message.MarkOutboundAccepted(acceptedAtUtc);
        foreach (var callback in await messages.ListDeliveryEventsAsync(receipt.ProviderScope, receipt.ProviderMessageId, cancellationToken))
            message.ApplyDeliveryStatus(callback.Status, callback.OccurredAtUtc);
        messages.Add(message);
    }

    public async Task RecordRejectedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime rejectedAtUtc, CancellationToken cancellationToken)
    {
        if (receipt.SafeCode != WhatsAppSendFailures.PaymentRequired || string.IsNullOrWhiteSpace(receipt.ProviderScope)) return;
        var updated = await usage.MarkPaymentMissingAsync(receipt.ProviderScope, cancellationToken);
        if (updated is { OrganizationId: null })
            afterCommit.Add(ct => cache.RefreshAsync(ct));
    }
}

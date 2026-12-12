using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppDeliveryObserver(IWhatsAppMessageRepository messages, WhatsAppChannelUsageWriter usage,
    IWhatsAppChannelCache cache, IAfterCommit afterCommit, WhatsAppDeliveryStatusWriter deliveryStatuses,
    IWhatsAppChannelRepository channels, IMessageQueue messageQueue, WhatsAppOutboxRetentionWriter retention,
    WhatsAppAssistantSettlementWriter assistant) : IOutboxDeliveryObserver
{
    public string Key => "whatsapp";
    public bool ObservesSettlements => true;

    public async Task RecordSettlementAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await deliveryStatuses.RecordSettlementAsync(messageId, cancellationToken);
        await assistant.RecordAsync(messageId, expired: false, cancellationToken);
    }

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
            nameof(WhatsAppMessageKind.Media) => WhatsAppMessageKind.Media,
            _ => WhatsAppMessageKind.Template,
        };
        var originalUserId = await messages.GetOutboxUserIdAsync(messageId, cancellationToken);
        var message = WhatsAppMessage.Create(receipt.ProviderScope, receipt.ProviderMessageId, "accepted", WhatsAppMessageDirection.Outbound,
            kind, WhatsAppMessageStatus.Sent, acceptedAtUtc, acceptedAtUtc, outboxMessageId: messageId, originalUserId: originalUserId);
        message.MarkOutboundAccepted(acceptedAtUtc);
        // Un callback que llegó antes que la aceptación se reproduce acá; un failed trae su motivo (por ejemplo, falta de pago).
        string? replayedFailure = null;
        foreach (var callback in await messages.ListDeliveryEventsAsync(receipt.ProviderScope, receipt.ProviderMessageId, cancellationToken))
            if (message.ApplyDeliveryStatus(callback.Status, callback.OccurredAtUtc) && callback.Status == WhatsAppMessageStatus.Failed)
                replayedFailure = callback.FailureReason;
        messages.Add(message);
        var failureReason = message.Status == WhatsAppMessageStatus.Failed ? replayedFailure ?? WhatsAppSendFailures.Rejected : null;
        await deliveryStatuses.RecordPlatformStatusAsync(messageId, message.Status, receipt.ProviderMessageId, failureReason,
            cancellationToken, notify: false);
        if (message.Status is WhatsAppMessageStatus.Delivered or WhatsAppMessageStatus.Read or WhatsAppMessageStatus.Failed
            && await channels.GetActiveAsync(receipt.ProviderScope, cancellationToken) is { OrganizationId: not null } channel)
        {
            var eventType = WhatsAppDeliveryStatusPolicy.ToQueuedEventType(message.Status);
            if (!await messages.ExistsDeliveryEventAsync(messageId, eventType, cancellationToken))
            {
                messages.Add(message.Status == WhatsAppMessageStatus.Failed
                    ? WhatsAppMessage.DeliveryFailure(receipt.ProviderScope, receipt.ProviderMessageId, messageId, channel.Id,
                        replayedFailure ?? WhatsAppSendFailures.Rejected, message.OccurredAtUtc, acceptedAtUtc)
                    : WhatsAppMessage.DeliveryStatus(receipt.ProviderScope, receipt.ProviderMessageId, messageId, channel.Id,
                        message.Status, message.OccurredAtUtc, acceptedAtUtc));
                await messageQueue.SendAsync(new DrainWhatsAppInbound(null), cancellationToken);
            }
        }
    }

    public async Task RecordRejectedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime rejectedAtUtc, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(receipt.ProviderScope)) return;
        var updated = receipt.SafeCode switch
        {
            WhatsAppSendFailures.PaymentRequired => await usage.MarkPaymentMissingAsync(receipt.ProviderScope, cancellationToken),
            WhatsAppSendFailures.TokenInvalid => await usage.MarkReconnectRequiredAsync(receipt.ProviderScope, cancellationToken),
            _ => null,
        };
        if (updated is { OrganizationId: null })
            afterCommit.Add(ct => cache.RefreshAsync(ct));
    }

    public async Task RecordExpiredAsync(Guid messageId, DateTime expiredAtUtc, CancellationToken cancellationToken)
    {
        await retention.ConsolidateExpiredAsync(messageId, expiredAtUtc, cancellationToken);
        await assistant.RecordAsync(messageId, expired: true, cancellationToken);
    }
}

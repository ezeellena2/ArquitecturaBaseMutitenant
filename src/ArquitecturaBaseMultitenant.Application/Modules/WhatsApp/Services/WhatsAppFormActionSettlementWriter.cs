using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFormActionSettlementWriter(IWhatsAppFormActionReader records,
    IEnumerable<IStructuredActionSettlementObserver> observers)
{
    internal async Task ObserveOutboxAsync(WhatsAppChatMessage message, CancellationToken ct)
    {
        if (message.FormActionNoticeId is not null && message.OutboxMessageId is { } id
            && (await records.ListStatesAsync([id], ct)).SingleOrDefault() is { } state)
            await NotifyAsync(state.ToStructuredState(), ct);
    }

    internal Task ObserveChatAsync(WhatsAppChatMessageBase message, CancellationToken ct)
    {
        if (message is not WhatsAppChatMessage { FormActionNoticeId: not null, OutboxMessageId: { } id }) return Task.CompletedTask;
        var state = message.Status switch
        {
            WhatsAppChatMessageStatus.Sent => StructuredActionDeliveryState.Sent,
            WhatsAppChatMessageStatus.Delivered => StructuredActionDeliveryState.Delivered,
            WhatsAppChatMessageStatus.Read => StructuredActionDeliveryState.Read,
            WhatsAppChatMessageStatus.Failed => StructuredActionDeliveryState.Failed,
            WhatsAppChatMessageStatus.Uncertain => StructuredActionDeliveryState.Unconfirmed,
            _ when message.ReviewedAtUtc is not null => StructuredActionDeliveryState.Unconfirmed,
            _ => StructuredActionDeliveryState.Pending,
        };
        return NotifyAsync(new StructuredActionState(id, state, message.FailureReason, message.ReviewedByUserId, message.ReviewedAtUtc), ct);
    }

    private async Task NotifyAsync(StructuredActionState state, CancellationToken ct)
    {
        if (state.State == StructuredActionDeliveryState.Pending) return;
        foreach (var observer in observers)
            await observer.ObserveAsync(state, ct);
    }
}

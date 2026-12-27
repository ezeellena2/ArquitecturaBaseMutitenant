using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;


/// <summary>Reserva lugares dentro de la ventana de la difusión y devuelve solo las salidas retiradas sin intento.</summary>
internal sealed class WhatsAppBroadcastQueueWriter(IWhatsAppBroadcastReader reader, IWhatsAppContactReader contacts, IOutbox outbox,
    WhatsAppBroadcastSettlementWriter settlements, WhatsAppBroadcastTriggerIssuer triggers)
{
    internal async Task EnqueueAsync(WhatsAppBroadcast broadcast, WhatsAppTemplateRow template, WhatsAppBroadcastChannelRow channel,
        IReadOnlyList<WhatsAppBroadcastRecipient> pending, DateTime nowUtc, TimeSpan validity, CancellationToken ct)
    {
        var currentSecondStartUtc = WhatsAppFeature.TruncateToSecond(nowUtc);
        var queueWindow = await reader.FindQueueWindowAsync(channel.Id, currentSecondStartUtc, ct);
        var perSecondLimit = WhatsAppFeature.MessagesPerSecond(queueWindow.Coexistence);
        var slotSecondUtc = queueWindow.TailAtUtc is { } tail ? WhatsAppFeature.TruncateToSecond(tail) : currentSecondStartUtc;
        var countInSlot = queueWindow.TailAtUtc is null ? 0 : queueWindow.TailCount;
        var consents = await contacts.ListConsentsAsync([.. pending.Select(recipient => recipient.CustomerId)], ct);
        foreach (var recipient in pending)
        {
            if (!consents.TryGetValue(recipient.CustomerId, out var consent) || consent != WhatsAppConsent.Accepted)
            {
                recipient.MarkUnsubscribed(nowUtc);
                continue;
            }
            if (countInSlot >= perSecondLimit)
            {
                slotSecondUtc = slotSecondUtc.AddSeconds(1);
                countInSlot = 0;
            }
            var notBeforeUtc = slotSecondUtc <= currentSecondStartUtc ? nowUtc : slotSecondUtc;
            if (notBeforeUtc >= broadcast.EffectiveSendUntilUtc)
            {
                broadcast.MarkWindowFull();
                break;
            }
            var discardAfterUtc = OutboxValidityPeriods.ComputeDeadlineUtc(nowUtc, validity, notBeforeUtc, broadcast.EffectiveSendUntilUtc);
            // Lleva la organización: la cola no lo manda mientras esté suspendida, su módulo apagado o su canal bloqueado.
            var message = new WhatsAppOutboundMessage(channel.PhoneNumberId, recipient.WaId, template.MetaName, template.MetaLanguage,
                broadcast.Variables, ChannelId: channel.Id,
                QuickReplyPayload: template.HasUnsubscribeButton ? BotButtons.Unsubscribe : null, BroadcastOrganizationId: broadcast.TenantId,
                BroadcastId: broadcast.Id, DeliveryExpiresAtUtc: discardAfterUtc);
            recipient.MarkQueued(outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message),
                options: message.QueueOptions(OutboxPriority.Notice, discardAfterUtc, notBeforeUtc)), nowUtc, broadcast.ScheduleRevision);
            countInSlot++;
        }
    }

    internal async Task<int> WithdrawAsync(IReadOnlyList<WhatsAppBroadcastRecipient> queued, DateTime nowUtc, CancellationToken ct)
    {
        var withdrawn = await outbox.WithdrawAsync([.. queued.Select(recipient => recipient.OutboxMessageId!.Value)], ct);
        foreach (var recipient in queued)
            if (withdrawn.Contains(recipient.OutboxMessageId!.Value)) recipient.ReturnToPending(nowUtc);
        return withdrawn.Count;
    }

    internal async Task<bool> ReconcileAsync(WhatsAppBroadcast broadcast, int limit, DateTime nowUtc, TimeSpan validity,
        TriggerWhatsAppBroadcast? trigger, CancellationToken ct)
    {
        if (await settlements.ReconcileAsync(broadcast, limit, ct)) return true;
        if (broadcast.IsWindowExpired(nowUtc, validity)) broadcast.ExpireWindow(nowUtc);
        else if (trigger is { Closing: true })
            await triggers.ScheduleAtAsync(trigger, broadcast.EffectiveSendUntilUtc, ct);
        return false;
    }
}

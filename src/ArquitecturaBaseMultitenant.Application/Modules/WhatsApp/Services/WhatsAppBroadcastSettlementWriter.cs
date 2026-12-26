using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Lee solo resultados firmes del outbox, después de su commit. Primero bloquea la campaña, después los destinatarios
/// todavía vinculados. No toma el lock del outbox ni conserva la transacción durante una llamada a Meta. Si alguien devuelve su lugar del
/// cupo, avisa a la organización: puede haber otra difusión esperándolo.
/// </summary>
internal sealed class WhatsAppBroadcastSettlementWriter(IWhatsAppBroadcastRepository broadcasts, IWhatsAppBroadcastDeliveryReader reader,
    WhatsAppBroadcastChannelResolver channels, WhatsAppBroadcastTriggerIssuer triggers, ITenantContext tenant, TimeProvider clock)
{
    internal async Task RecordAsync(Guid outboxMessageId, CancellationToken ct)
    {
        if (tenant.TenantId is null || await reader.FindAsync(outboxMessageId, ct) is not { } row
            || row.NextAttemptAtUtc is not null || row.LeaseId is not null || row.Status == OutboxStatus.Pending) return;
        if (await broadcasts.GetForUpdateAsync(row.BroadcastId, null, ct) is not { } campaign
            || await broadcasts.GetByOutboxMessageForUpdateAsync(outboxMessageId, ct) is not { } recipient
            || recipient.BroadcastId != campaign.Id) return;

        await ApplyAsync(campaign, [recipient], new Dictionary<Guid, WhatsAppConsolidatedOutcome>
        { [outboxMessageId] = Outcome(row) }, ct);
    }

    /// <summary>La señal de la campaña también cubre la caída entre confirmar el outbox y ejecutar su observador.</summary>
    internal async Task<bool> ReconcileAsync(WhatsAppBroadcast broadcast, int limit, CancellationToken ct)
    {
        var rows = await reader.ListSettledAsync(broadcast.Id, limit + 1, ct);
        if (rows.Count == 0) return false;
        var outcomes = rows.Take(limit).ToDictionary(row => row.OutboxMessageId, Outcome);
        var recipients = await broadcasts.ListByOutboxMessagesAsync([.. outcomes.Keys], ct);
        await ApplyAsync(broadcast, recipients, outcomes, ct);
        return rows.Count > limit;
    }

    /// <summary>Antes de purgar, una tanda de resultados para varias campañas. El orden de locks es estable entre copias.</summary>
    internal async Task RetainAsync(IReadOnlyDictionary<Guid, WhatsAppConsolidatedOutcome> outcomes, CancellationToken ct)
    {
        var keys = outcomes.Keys.ToArray();
        var campaigns = new Dictionary<Guid, WhatsAppBroadcast>();
        foreach (var id in await reader.ListCampaignIdsAsync(keys, ct))
            if (await broadcasts.GetForUpdateAsync(id, null, ct) is { } campaign) campaigns.Add(id, campaign);

        var recipients = await broadcasts.ListByOutboxMessagesAsync(keys, ct);
        foreach (var group in recipients.GroupBy(row => row.BroadcastId))
            await ApplyAsync(campaigns.GetValueOrDefault(group.Key), [.. group], outcomes, ct);
    }

    private async Task ApplyAsync(WhatsAppBroadcast? campaign, IReadOnlyList<WhatsAppBroadcastRecipient> recipients,
        IReadOnlyDictionary<Guid, WhatsAppConsolidatedOutcome> outcomes, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var current = false;
        TimeSpan? validity = null;
        var placed = recipients.Where(recipient => recipient.QueuedAtUtc is not null).ToArray();
        foreach (var recipient in recipients)
        {
            if (recipient.OutboxMessageId is not { } id || !outcomes.TryGetValue(id, out var outcome)) continue;
            var changedAtUtc = outcome.OccurredAtUtc > nowUtc ? nowUtc : outcome.OccurredAtUtc;
            var sameRevision = campaign is not null && recipient.BroadcastId == campaign.Id && recipient.ScheduleRevision == campaign.ScheduleRevision;
            current |= sameRevision;
            if (outcome.RecipientStatus == WhatsAppRecipientStatus.Failed)
            {
                if (outcome.FailureReason == WhatsAppBroadcastPermit.ConsentWithdrawn)
                {
                    if (AwaitingAcceptance(recipient)) recipient.MarkUnsubscribed(changedAtUtc);
                    continue;
                }

                if (sameRevision && campaign is not null && campaign.Status != WhatsAppBroadcastStatus.Cancelled
                    && outcome.FailureReason == OutboxMessage.ExpiredCode && AwaitingAcceptance(recipient))
                {
                    validity ??= await channels.BroadcastValidityAsync(ct);
                    if (campaign.IsWindowExpired(nowUtc, validity.Value))
                    {
                        campaign.Reopen();
                        campaign.TightenWindow(validity.Value);
                        campaign.ExpireWindow(nowUtc);
                        recipient.ReturnToPending(nowUtc);
                        continue;
                    }
                }
            }
            recipient.ConsolidateOutbox(outcome.RecipientStatus, changedAtUtc, outcome.FailureReason);
        }

        if (placed.Any(recipient => recipient.QueuedAtUtc is null))
            await triggers.ReviewAsync(ct, WhatsAppBroadcastTriggerIssuer.BurstDelay);
        // EF todavía no envió los cambios de esta tanda. Se comprueba en memoria y en la base el resto de la audiencia.
        if (!current || campaign is null || recipients.Any(row => row.Status is WhatsAppRecipientStatus.Pending or WhatsAppRecipientStatus.Queued))
            return;
        if (!await reader.HasUnfinishedAsync(campaign.Id, [.. recipients.Select(row => row.Id)], ct))
            campaign.FinishAfterSettlement(nowUtc);
    }

    private static bool AwaitingAcceptance(WhatsAppBroadcastRecipient recipient) =>
        recipient.Status == WhatsAppRecipientStatus.Queued || recipient.Status == WhatsAppRecipientStatus.Sent && recipient.QueuedAtUtc is null;

    private WhatsAppConsolidatedOutcome Outcome(WhatsAppBroadcastDeliveryRow row) =>
        WhatsAppConsolidatedOutcome.FromOutbox(row.Status, row.LastErrorCode, row.SentAtUtc ?? clock.GetUtcNow().UtcDateTime);
}

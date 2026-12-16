using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppBroadcastDeliveryReader(ApplicationDbContext context, ITenantContext tenant)
    : IWhatsAppBroadcastDeliveryReader
{
    public Task<WhatsAppBroadcastDeliveryRow?> FindAsync(Guid outboxMessageId, CancellationToken ct) =>
        Deliveries(outboxMessageId, null).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WhatsAppBroadcastDeliveryRow>> ListSettledAsync(Guid broadcastId, int limit, CancellationToken ct) =>
        await Deliveries(null, broadcastId).Take(limit).ToArrayAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListCampaignIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var ids = outboxMessageIds.ToArray();
        return await context.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.OutboxMessageId != null && ids.Contains(row.OutboxMessageId.Value)
                && (row.Status == WhatsAppRecipientStatus.Queued || row.Status == WhatsAppRecipientStatus.Sent && row.QueuedAtUtc == null))
            .Select(row => row.BroadcastId).Distinct().OrderBy(id => id).Take(ids.Length).ToArrayAsync(ct);
    }

    public Task<bool> HasUnfinishedAsync(Guid broadcastId, IReadOnlyCollection<Guid> settledRecipientIds, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var ids = settledRecipientIds.ToArray();
        return context.Set<WhatsAppBroadcastRecipient>().AsNoTracking().AnyAsync(row => row.TenantId == tenantId
            && row.BroadcastId == broadcastId && !ids.Contains(row.Id)
            && (row.Status == WhatsAppRecipientStatus.Pending || row.Status == WhatsAppRecipientStatus.Queued), ct);
    }

    private IQueryable<WhatsAppBroadcastDeliveryRow> Deliveries(Guid? outboxMessageId, Guid? settledBroadcastId)
    {
        var tenantId = tenant.RequiredTenantId;
        return from recipient in context.Set<WhatsAppBroadcastRecipient>().AsNoTracking()
               join message in context.OutboxMessages.AsNoTracking() on recipient.OutboxMessageId equals (Guid?)message.Id
               where recipient.TenantId == tenantId && message.TenantId == tenantId && message.Channel == "whatsapp"
                   && (outboxMessageId == null || message.Id == outboxMessageId)
                   && (settledBroadcastId == null || recipient.BroadcastId == settledBroadcastId && message.LeaseId == null
                       && message.NextAttemptAtUtc == null && message.Status != OutboxStatus.Pending
                       && (recipient.Status == WhatsAppRecipientStatus.Queued
                           || recipient.Status == WhatsAppRecipientStatus.Sent && recipient.QueuedAtUtc == null && message.Status != OutboxStatus.Sent))
               orderby message.Id
               select new WhatsAppBroadcastDeliveryRow(message.Id, recipient.BroadcastId, recipient.CustomerId, recipient.WaId,
                   recipient.Status, recipient.ScheduleRevision, recipient.QueuedAtUtc, message.Status, message.NextAttemptAtUtc,
                   message.LeaseId, message.LeaseExpiresAtUtc, message.DiscardAfterUtc, message.SentAtUtc, message.LastErrorCode);
    }
}

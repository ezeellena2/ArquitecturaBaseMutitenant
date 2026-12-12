using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormActionRecipientRepository(ApplicationDbContext context, ITenantContext tenant) : IFormActionRecipientRepository
{
    public async Task<IReadOnlyList<FormActionRecipient>> LockWhatsAppDeliveriesAsync(Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var channel = nameof(FormActionRecipientChannel.WhatsApp);
        return await context.Set<FormActionRecipient>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormActionRecipients"
            WHERE "TenantId" = {tenantId} AND "Channel" = {channel} AND "OutboxMessageId" = {messageId}
            ORDER BY "Id" FOR NO KEY UPDATE
            """).ToArrayAsync(ct);
    }

    public void Add(FormActionRecipient recipient) => context.Set<FormActionRecipient>().Add(recipient);

    public Task<bool> HasRecipientsAsync(Guid executionId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormActionRecipient>().AsNoTracking().AnyAsync(row => row.TenantId == tenantId && row.ExecutionId == executionId, ct);
    }

    public async Task<FormActionRecipientDeliveryRow> ReadEmailDeliveryAsync(FormActionRecipient recipient, CancellationToken ct)
    {
        if (recipient.Channel == FormActionRecipientChannel.Email && recipient.OutboxMessageId is { } id
            && (await ReadEmailDeliveriesAsync([id], ct)).GetValueOrDefault(id) is { } delivery)
            return delivery;
        return new FormActionRecipientDeliveryRow(recipient.State, recipient.FailureCode, null);
    }

    public async Task<IReadOnlyDictionary<Guid, FormActionRecipientDeliveryRow>> ReadEmailDeliveriesAsync(
        IReadOnlyCollection<Guid> messageIds, CancellationToken ct)
    {
        if (messageIds.Count == 0) return new Dictionary<Guid, FormActionRecipientDeliveryRow>();
        var tenantId = tenant.RequiredTenantId;
        Guid[] ids = [.. messageIds];
        var rows = await context.OutboxMessages.AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.Channel == OutboxChannel.Email && ids.Contains(row.Id))
            .Select(row => new { row.Id, row.Status, row.LastErrorCode, row.NextAttemptAtUtc }).ToArrayAsync(ct);
        return rows.ToDictionary(row => row.Id,
            row => FormActionEmailDelivery.Read(row.Status, row.LastErrorCode, row.NextAttemptAtUtc is not null));
    }

    public async Task<IReadOnlyList<FormActionRecipient>> ListDeliveriesAsync(FormActionRecipientChannel channel,
        IReadOnlyCollection<Guid> messageIds, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var ids = messageIds.ToArray();
        return await context.Set<FormActionRecipient>().Where(row => row.TenantId == tenantId
                && row.Channel == channel && row.OutboxMessageId != null && ids.Contains(row.OutboxMessageId.Value))
            .OrderBy(row => row.Id).ToArrayAsync(ct);
    }
}

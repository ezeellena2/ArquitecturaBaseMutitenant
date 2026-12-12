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
    public void Add(FormActionRecipient recipient) => context.Set<FormActionRecipient>().Add(recipient);

    public Task<bool> HasRecipientsAsync(Guid executionId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormActionRecipient>().AsNoTracking().AnyAsync(row => row.TenantId == tenantId && row.ExecutionId == executionId, ct);
    }

    public async Task<FormActionRecipientDeliveryRow> ReadEmailDeliveryAsync(FormActionRecipient recipient, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        if (recipient.Channel == FormActionRecipientChannel.Email && recipient.OutboxMessageId is { } id)
        {
            var delivery = await context.OutboxMessages.AsNoTracking()
                .Where(row => row.Id == id && row.TenantId == tenantId && row.Channel == OutboxChannel.Email)
                .Select(row => new { row.Status, row.LastErrorCode, row.NextAttemptAtUtc })
                .SingleOrDefaultAsync(ct);
            if (delivery is not null)
                return FormActionEmailDelivery.Read(delivery.Status, delivery.LastErrorCode, delivery.NextAttemptAtUtc is not null);
        }
        return new FormActionRecipientDeliveryRow(recipient.State, recipient.FailureCode, null);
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

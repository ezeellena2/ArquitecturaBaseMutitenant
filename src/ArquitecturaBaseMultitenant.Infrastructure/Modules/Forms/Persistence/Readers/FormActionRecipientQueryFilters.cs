using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal static class FormActionRecipientQueryFilters
{
    internal static IQueryable<FormActionRecipient> Unresolved(ApplicationDbContext context, Guid tenantId)
    {
        var failedMessages = context.OutboxMessages.AsNoTracking().Where(message => message.TenantId == tenantId
            && message.LastErrorCode != StructuredActionErrors.NoLongerInRoleCode
            && message.LastErrorCode != StructuredActionErrors.RecordNotCurrentCode
            && (message.Status == OutboxStatus.Uncertain || message.Status == OutboxStatus.Cancelled
                || (message.Status == OutboxStatus.Failed && message.NextAttemptAtUtc == null)));
        return context.Set<FormActionRecipient>().AsNoTracking().Where(recipient => recipient.TenantId == tenantId
            && recipient.FailureCode != FormActionRecipient.ReviewedFailureCode
            && (recipient.State == FormActionRecipientState.Failed || recipient.State == FormActionRecipientState.Unconfirmed
                || (recipient.OutboxMessageId != null && failedMessages.Any(message => message.Id == recipient.OutboxMessageId))));
    }
}

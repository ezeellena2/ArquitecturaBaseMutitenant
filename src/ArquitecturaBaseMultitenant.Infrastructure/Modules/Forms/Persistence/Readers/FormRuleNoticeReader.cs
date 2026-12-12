using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormRuleNoticeReader(ApplicationDbContext context, ITenantContext tenant) : IFormRuleNoticeReader
{
    public async Task<IReadOnlyList<FormFailedRuleNoticeRow>> ListFailedAsync(int limit, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await (from recipient in context.Set<FormActionRecipient>().AsNoTracking()
                      where recipient.TenantId == tenantId && (recipient.State == FormActionRecipientState.Failed
                          || recipient.State == FormActionRecipientState.Unconfirmed)
                      join action in context.Set<FormActionExecution>().AsNoTracking().Where(row => row.TenantId == tenantId)
                          on recipient.ExecutionId equals action.Id
                      join record in context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId
                          && row.SupersededAtUtc == null && row.VoidedAtUtc == null) on action.RecordId equals record.Id
                      join form in context.Set<FormDefinition>().AsNoTracking().Where(row => row.TenantId == tenantId)
                          on record.DefinitionId equals form.Id
                      let occurred = action.LastRequestedAtUtc ?? action.CreatedAtUtc
                      orderby occurred descending, recipient.Id
                      select new FormFailedRuleNoticeRow(recipient.Id, recipient.Version, form.Id, record.Id, form.Prefix,
                          record.Number, occurred)).Take(limit).ToArrayAsync(ct);
    }
}

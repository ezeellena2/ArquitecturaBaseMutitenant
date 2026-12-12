using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormRecordWorkflowReader(ApplicationDbContext db, ITenantContext tenant) : IFormRecordWorkflowReader
{
    public async Task<CursorResult<FormWorkflowDeliveryEventRow>> ListDeliveryEventsAsync(Guid recordId,
        FormWorkflowDeliveryHistoryRequest request, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var events = from row in db.Set<FormActionDeliveryEvent>().AsNoTracking()
                     where row.TenantId == tenantId && row.RecordId == recordId
                     join execution in db.Set<FormActionExecution>().AsNoTracking()
                         on new { row.TenantId, Id = row.ExecutionId } equals new { execution.TenantId, execution.Id }
                     select new { row.Id, row.Kind, row.ExecutionId, row.RecipientId, row.ActorUserId, row.AtUtc, execution.Event };
        var page = await events.ToCursorResultAsync(request, row => row.AtUtc, row => row.Id, ct);
        return new CursorResult<FormWorkflowDeliveryEventRow>([.. page.Items.Select(row => new FormWorkflowDeliveryEventRow(
            row.Id, row.Kind, row.ExecutionId, row.RecipientId, row.ActorUserId, row.AtUtc, row.Event))], page.NextCursor, page.HasMore);
    }

    public async Task<FormRecordWorkflowRow?> FindAsync(Guid formId, Guid recordId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var record = await db.Set<FormRecord>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.DefinitionId == formId && row.Id == recordId, ct);
        if (record is null) return null;

        var approval = await db.Set<FormApprovalTask>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.DefinitionId == formId && row.RecordId == recordId)
            .OrderByDescending(row => row.RequestedAtUtc).ThenByDescending(row => row.Id).FirstOrDefaultAsync(ct);
        var actions = db.Set<FormActionExecution>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.DefinitionId == formId && row.RecordId == recordId);
        var executions = await actions.OrderBy(row => row.CreatedAtUtc).ThenBy(row => row.RuleId).ThenBy(row => row.Position)
            .ThenBy(row => row.Id).ToArrayAsync(ct);
        if (executions.Length == 0) return new FormRecordWorkflowRow(record, approval, [], [], []);

        var recipients = await (from recipient in db.Set<FormActionRecipient>().AsNoTracking()
                                where recipient.TenantId == tenantId
                                join execution in actions on recipient.ExecutionId equals execution.Id
                                orderby recipient.Id
                                select recipient).ToArrayAsync(ct);
        var documents = await (from document in db.Set<FormRecordDocument>().AsNoTracking()
                               where document.TenantId == tenantId && document.RecordId == recordId
                               join execution in actions.Where(action => action.State == FormActionExecutionState.Done)
                                   on document.ExecutionId equals execution.Id
                               join file in db.Set<StoredFile>().AsNoTracking()
                                   .Where(row => row.TenantId == tenantId && row.ReleasedAtUtc == null) on document.FileId equals file.Id
                               orderby document.CreatedAtUtc descending, document.Id
                               select document).ToArrayAsync(ct);
        return new FormRecordWorkflowRow(record, approval, executions, recipients, documents);
    }
}

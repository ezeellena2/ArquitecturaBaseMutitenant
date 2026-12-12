using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Una tarea aparece en todos los conteos y lecturas solo si la persona puede decidirla.</summary>
internal static class FormApprovalQueryFilters
{
    internal static IQueryable<FormApprovalTask> Pending(ApplicationDbContext context, Guid tenantId, FormApprovalViewer viewer)
    {
        var roleIds = viewer.RoleIds.ToArray();
        var userId = viewer.UserId;
        return from task in context.Set<FormApprovalTask>().AsNoTracking()
               join record in context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId)
                   on task.RecordId equals record.Id
               where task.TenantId == tenantId && task.State == FormApprovalState.Open && roleIds.Contains(task.RoleId)
                   && record.DefinitionId == task.DefinitionId && record.State == FormRecordState.PendingApproval
                   && record.SupersededAtUtc == null && record.VoidedAtUtc == null
                   && (task.SubmitterMayDecide || (record.RespondentUserId != userId && record.CorrectedByUserId != userId))
               select task;
    }
}

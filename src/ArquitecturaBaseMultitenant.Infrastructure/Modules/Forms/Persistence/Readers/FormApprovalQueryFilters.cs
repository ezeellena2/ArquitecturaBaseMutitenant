using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>La tarea abierta de una respuesta vigente y, para las colas personales, la autorización para decidirla.</summary>
internal static class FormApprovalQueryFilters
{
    internal static IQueryable<FormApprovalTask> Pending(ApplicationDbContext context, Guid tenantId, FormApprovalViewer viewer) =>
        OpenRecords(context, tenantId, viewer);

    internal static IQueryable<FormApprovalTask> OpenCurrent(ApplicationDbContext context, Guid tenantId) =>
        OpenRecords(context, tenantId, viewer: null);

    private static IQueryable<FormApprovalTask> OpenRecords(ApplicationDbContext context, Guid tenantId, FormApprovalViewer? viewer)
    {
        var restrictToViewer = viewer is not null;
        var roleIds = viewer?.RoleIds.ToArray() ?? [];
        var userId = viewer?.UserId ?? Guid.Empty;
        return from task in context.Set<FormApprovalTask>().AsNoTracking()
               join record in context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId) on task.RecordId equals record.Id
               where task.TenantId == tenantId && task.State == FormApprovalState.Open
                   && record.DefinitionId == task.DefinitionId && record.State == FormRecordState.PendingApproval
                   && record.SupersededAtUtc == null && record.VoidedAtUtc == null
                   && (!restrictToViewer || (roleIds.Contains(task.RoleId)
                       && (task.SubmitterMayDecide || (record.RespondentUserId != userId
                           && record.CorrectedByUserId != userId && task.PassedByUserId != userId))))
               select task;
    }
}

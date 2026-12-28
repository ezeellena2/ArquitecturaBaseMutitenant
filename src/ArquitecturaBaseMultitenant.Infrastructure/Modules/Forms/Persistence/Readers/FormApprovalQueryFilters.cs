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
        var correctors = Correctors(context, tenantId);
        return from task in context.Set<FormApprovalTask>().AsNoTracking()
               join record in context.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId) on task.RecordId equals record.Id
               where task.TenantId == tenantId && task.State == FormApprovalState.Open
                   && record.DefinitionId == task.DefinitionId && record.State == FormRecordState.PendingApproval
                   && record.SupersededAtUtc == null && record.VoidedAtUtc == null
                   && (!restrictToViewer || (roleIds.Contains(task.RoleId)
                       && (task.SubmitterMayDecide || (record.RespondentUserId != userId
                           && task.PassedByUserId != userId
                           && (record.CorrectionOfRecordId == null || !correctors.Any(row =>
                               row.HeadId == record.Id && row.DefinitionId == record.DefinitionId
                               && row.UserId == userId))))))
               select task;
    }

    // Tanto la cola como la decisión consultan los correctores desde la revisión en cuestión.
    // LATERAL sigue las claves anteriores en la misma sentencia, sin leer los textos del historial.
    internal static IQueryable<Corrector> Correctors(ApplicationDbContext context, Guid tenantId) =>
        context.Database.SqlQuery<Corrector>($"""
            SELECT head."Id" AS "HeadId", head."DefinitionId", chain."CorrectedByUserId" AS "UserId"
            FROM tenant."FormRecords" AS head
            CROSS JOIN LATERAL (
                WITH RECURSIVE corrections AS (
                    SELECT head."CorrectedByUserId", head."CorrectionOfRecordId"
                    UNION ALL
                    SELECT r."CorrectedByUserId", r."CorrectionOfRecordId"
                    FROM corrections JOIN tenant."FormRecords" AS r ON r."Id" = corrections."CorrectionOfRecordId"
                    WHERE r."TenantId" = {tenantId} AND r."DefinitionId" = head."DefinitionId" AND r."Number" = head."Number"
                )
                SELECT "CorrectedByUserId" FROM corrections WHERE "CorrectedByUserId" IS NOT NULL
            ) AS chain
            WHERE head."TenantId" = {tenantId}
            """);

    internal sealed record Corrector(Guid HeadId, Guid DefinitionId, Guid UserId);
}

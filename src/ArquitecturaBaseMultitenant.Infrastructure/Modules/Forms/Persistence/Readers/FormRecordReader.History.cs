using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed partial class FormRecordReader
{
    public async Task<PagedResult<FormRecordHistoryRow>?> ListHistoryAsync(Guid definitionId, Guid recordId, Guid? ownerId,
        FormRecordHistoryRequest request, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var records = context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId
            && record.DefinitionId == definitionId && (ownerId == null || record.RespondentUserId == ownerId));
        var current = await (from requested in records.Where(record => record.Id == recordId)
                             join latest in records.Where(record => record.SupersededAtUtc == null) on requested.Number equals latest.Number
                             select (Guid?)latest.Id).SingleOrDefaultAsync(ct);
        if (current is not { } currentId) return null;
        return await RevisionChain(tenantId, definitionId, currentId, ownerId).OrderBy(record => record.Depth)
            .Select(record => new FormRecordHistoryRow(record.Id, record.CorrectedAtUtc, record.CorrectedByUserId,
                record.CorrectionReason, record.Depth != 0))
            .ToPagedResultAsync(request, ct);
    }

    private IQueryable<HistoryRevision> RevisionChain(Guid tenantId, Guid definitionId, Guid headId, Guid? ownerId) =>
        Revisions(context, tenantId, ownerId).Where(row => row.DefinitionId == definitionId && row.HeadId == headId);

    // LATERAL permite que el historial y la cola elijan la cabecera por id en la misma sentencia.
    // Cada paso sigue la clave de la revisión anterior, incluso si dos correcciones tienen la misma fecha.
    internal static IQueryable<HistoryRevision> Revisions(ApplicationDbContext db, Guid tenantId, Guid? ownerId) =>
        db.Database.SqlQuery<HistoryRevision>($"""
            SELECT head."Id" AS "HeadId", head."DefinitionId", chain.*
            FROM tenant."FormRecords" AS head
            CROSS JOIN LATERAL (
                WITH RECURSIVE history AS (
                    SELECT head."Id", head."CorrectedAtUtc", head."CorrectedByUserId", head."CorrectionReason",
                        head."CorrectionOfRecordId", head."SourceKey", 0 AS "Depth"
                    UNION ALL
                    SELECT r."Id", r."CorrectedAtUtc", r."CorrectedByUserId", r."CorrectionReason",
                        r."CorrectionOfRecordId", r."SourceKey", history."Depth" + 1
                    FROM history JOIN tenant."FormRecords" AS r ON r."Id" = history."CorrectionOfRecordId"
                    WHERE r."TenantId" = {tenantId} AND r."DefinitionId" = head."DefinitionId" AND r."Number" = head."Number"
                        AND ({ownerId}::uuid IS NULL OR r."RespondentUserId" = {ownerId})
                )
                SELECT * FROM history
            ) AS chain
            WHERE head."TenantId" = {tenantId} AND ({ownerId}::uuid IS NULL OR head."RespondentUserId" = {ownerId})
            """);

    internal sealed record HistoryRevision(Guid HeadId, Guid DefinitionId, Guid Id, DateTime? CorrectedAtUtc, Guid? CorrectedByUserId,
        string? CorrectionReason, Guid? CorrectionOfRecordId, string SourceKey, int Depth)
    {
        public override string ToString() => nameof(HistoryRevision);
    }

    public async Task<FormLifecycleWorkflowRow> ReadLifecycleWorkflowAsync(Guid definitionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var records = context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId && record.DefinitionId == definitionId);
        var tasks = context.Set<FormApprovalTask>().AsNoTracking().Where(task => task.TenantId == tenantId && task.DefinitionId == definitionId);
        var open = FormApprovalQueryFilters.OpenCurrent(context, tenantId).Where(task => task.DefinitionId == definitionId);
        var documents = context.Set<FormRecordDocument>().AsNoTracking().Where(document => document.TenantId == tenantId);
        var state = await context.Set<FormDefinitionState>().AsNoTracking()
            .Where(form => form.TenantId == tenantId && form.DefinitionId == definitionId)
            .Select(form => new FormLifecycleWorkflowRow(open.Count(),
                tasks.Any() || documents.Any(document => records.Any(record => record.Id == document.RecordId))))
            .SingleOrDefaultAsync(ct);
        return state ?? new FormLifecycleWorkflowRow(0, false);
    }
}

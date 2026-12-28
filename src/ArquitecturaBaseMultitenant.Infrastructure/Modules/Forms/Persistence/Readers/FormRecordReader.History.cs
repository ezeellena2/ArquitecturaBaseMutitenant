using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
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

    // Arranca en el índice de la vigente y sigue las claves primarias de las anteriores, en el orden real de corrección.
    private IQueryable<HistoryRevision> RevisionChain(Guid tenantId, Guid definitionId, Guid headId, Guid? ownerId) =>
        context.Database.SqlQuery<HistoryRevision>($"""
            WITH RECURSIVE history AS (
                SELECT r."Id", r."CorrectedAtUtc", r."CorrectedByUserId", r."CorrectionReason", r."CorrectionOfRecordId",
                    r."SourceKey", r."Number", 0 AS "Depth"
                FROM tenant."FormRecords" AS r
                WHERE r."TenantId" = {tenantId} AND r."DefinitionId" = {definitionId} AND r."Id" = {headId}
                    AND ({ownerId}::uuid IS NULL OR r."RespondentUserId" = {ownerId})
                UNION ALL
                SELECT r."Id", r."CorrectedAtUtc", r."CorrectedByUserId", r."CorrectionReason", r."CorrectionOfRecordId",
                    r."SourceKey", r."Number", history."Depth" + 1
                FROM history JOIN tenant."FormRecords" AS r ON r."Id" = history."CorrectionOfRecordId"
                WHERE r."TenantId" = {tenantId} AND r."DefinitionId" = {definitionId} AND r."Number" = history."Number"
                    AND ({ownerId}::uuid IS NULL OR r."RespondentUserId" = {ownerId})
            )
            SELECT * FROM history
            """);

    private sealed record HistoryRevision(Guid Id, DateTime? CorrectedAtUtc, Guid? CorrectedByUserId, string? CorrectionReason,
        Guid? CorrectionOfRecordId, string SourceKey, int Number, int Depth)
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

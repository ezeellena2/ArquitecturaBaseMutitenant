using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// El detalle de una respuesta y su lugar en la planilla (E15, B7): la respuesta sale de las mismas versiones fijas del pedido que la
/// planilla, y la navegación, de <see cref="FormRecordQueryFilters.Navigate"/>, con los mismos filtros y la misma clave de orden.
/// </summary>
internal sealed partial class FormRecordReader
{
    public async Task<FormRecordDetailRow?> FindAsync(FormRecordQuery query, Guid recordId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var tenantId = tenantContext.RequiredTenantId;
        var current = FormRecordQueryFilters.Records(context, tenantId, query with { IncludeVoided = true });
        var revisions = FormRecordQueryFilters.Records(context, tenantId, query, includeSuperseded: true);
        var records = revisions.Where(record => record.Id == recordId);
        var approvals = context.Set<FormApprovalTask>().AsNoTracking()
            .Where(task => task.TenantId == tenantId && task.DefinitionId == query.DefinitionId && task.DecidedAtUtc != null);
        var documents = DocumentRecordIds(tenantId);
        var found = await (from record in records
                           join row in records.Select(PageRow(tenantId, query.DefinitionId)) on record.Id equals row.Id
                           join version in context.Set<FormVersion>().AsNoTracking().Where(version => version.TenantId == tenantId)
                               on record.VersionId equals version.Id
                           let previousId = revisions.Where(previous => previous.Id == record.CorrectionOfRecordId
                               && previous.Number == record.Number).Select(previous => (Guid?)previous.Id).FirstOrDefault()
                           select new
                           {
                               Row = row,
                               record.SourceKey,
                               record.CorrectionOfRecordId,
                               record.Version,
                               record.CorrectedByUserId,
                               record.CorrectedAtUtc,
                               record.CorrectionReason,
                               record.VoidedByUserId,
                               record.VoidedAtUtc,
                               record.VoidReason,
                               version.TitlesJson,
                               SupersededBy = record.SupersededAtUtc == null ? null : current.Where(latest => latest.Number == record.Number)
                                   .Select(latest => (Guid?)latest.Id).FirstOrDefault(),
                               PreviousRevisionId = previousId,
                               PreviousApproval = approvals.Where(task => task.RecordId == previousId && task.State == FormApprovalState.Approved)
                                   .OrderByDescending(task => task.DecidedAtUtc).ThenByDescending(task => task.Id)
                                   .Select(task => new FormPreviousApprovalRow(query.OwnRespondentUserId == null ? task.DecidedByUserId : null,
                                       task.DecidedAtUtc!.Value)).FirstOrDefault(),
                               PreviousHasPdf = documents.Any(id => id == previousId),
                               Rejection = query.OwnRespondentUserId == null ? null : approvals
                                   .Where(task => task.RecordId == record.Id && task.State == FormApprovalState.Rejected)
                                   .OrderByDescending(task => task.DecidedAtUtc).ThenByDescending(task => task.Id)
                                   .Select(task => new FormOwnRejectionResponse(task.Reason, task.DecidedAtUtc!.Value)).FirstOrDefault(),
                           })
            .SingleOrDefaultAsync(ct);
        if (found is null) return null;

        var sourceKey = found.CorrectionOfRecordId is null || found.Row.Channel == FormRecord.WebChannel ? found.SourceKey
            : await RevisionChain(tenantId, query.DefinitionId, recordId, query.OwnRespondentUserId)
                .Where(revision => revision.CorrectionOfRecordId == null)
                .Select(revision => revision.SourceKey).SingleOrDefaultAsync(ct) ?? found.SourceKey;
        var values = await ValuesAsync(tenantId, [recordId], ct);
        return new FormRecordDetailRow(found.Row, sourceKey, found.TitlesJson, values)
        {
            SupersededBy = found.SupersededBy,
            PreviousRevisionId = found.PreviousRevisionId,
            PreviousApproval = found.PreviousApproval,
            PreviousHasPdf = found.PreviousHasPdf,
            CorrectionReason = found.CorrectionReason,
            Version = found.Version,
            CorrectedByUserId = found.CorrectedByUserId,
            CorrectedAtUtc = found.CorrectedAtUtc,
            VoidedByUserId = found.VoidedByUserId,
            VoidedAtUtc = found.VoidedAtUtc,
            VoidReason = found.VoidReason,
            Rejection = found.Rejection,
            Files = await FilesAsync(tenantId, [recordId], ct),
            ItemValues = values.Any(value => value.Type == FormQuestionType.Rows)
                ? await ListRowValuesByRecordIdsAsync(tenantId, [recordId], ct)
                : [],
        };
    }

    public Task<FormRecordNavigationResponse?> FindNavigationAsync(FormRecordQuery query, Guid recordId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return FormRecordQueryFilters.Navigate(context, tenantContext.RequiredTenantId, query, recordId).SingleOrDefaultAsync(ct);
    }
}

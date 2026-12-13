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
                               record.SourceDocumentId,
                               record.CorrectionOfRecordId,
                               record.SuggestedByRecordId,
                               HasSuggestions = context.Set<FormRecord>().Any(next => next.TenantId == tenantId
                                   && next.SuggestedByRecordId == record.Id),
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

        var original = found.CorrectionOfRecordId is null || found.Row.Channel == FormRecord.WebChannel ? null
            : await RevisionChain(tenantId, query.DefinitionId, recordId, query.OwnRespondentUserId)
                .Where(revision => revision.CorrectionOfRecordId == null)
                .Select(revision => new { revision.Id, revision.SourceKey }).SingleOrDefaultAsync(ct);
        var sourceKey = original?.SourceKey ?? found.SourceKey;
        var storedValues = await ValuesAsync(tenantId, original is null ? [recordId] : [recordId, original.Id], ct);
        var values = original is null ? storedValues : [.. storedValues.Where(value => value.RecordId == recordId)];
        return new FormRecordDetailRow(found.Row, sourceKey, found.TitlesJson, values)
        {
            SupersededBy = found.SupersededBy,
            SourceDocumentId = found.SourceDocumentId,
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
            Chain = found.HasSuggestions || found.SuggestedByRecordId is not null || original is not null
                ? await ListChainAsync(tenantId, recordId, original?.Id, found.SuggestedByRecordId, query.OwnRespondentUserId, ct) : null,
            OriginalValues = original is null ? null : [.. storedValues.Where(value => value.RecordId == original.Id)],
            Files = await FilesAsync(tenantId, [recordId], ct),
            ItemValues = values.Any(value => value.Type == FormQuestionType.Rows)
                ? await ListRowValuesByRecordIdsAsync(tenantId, [recordId], ct)
                : [],
        };
    }

    private async Task<IReadOnlyList<FormRecordChainItemResponse>?> ListChainAsync(Guid tenantId, Guid recordId, Guid? originalId,
        Guid? previousId, Guid? ownerId, CancellationToken ct)
    {
        var rows = await (from record in context.Set<FormRecord>().AsNoTracking()
                          where record.TenantId == tenantId && (ownerId == null || record.RespondentUserId == ownerId)
                              && (record.Id == previousId || (record.SuggestedByRecordId == recordId
                                  || originalId != null && record.SuggestedByRecordId == originalId) && record.SupersededAtUtc == null)
                          join definition in context.Set<FormDefinition>().Where(form => form.TenantId == tenantId)
                              on record.DefinitionId equals definition.Id
                          join version in context.Set<FormVersion>().Where(version => version.TenantId == tenantId)
                              on record.VersionId equals version.Id
                          orderby record.Id == previousId descending, record.SubmittedAtUtc, record.Id
                          select new { record.Id, record.DefinitionId, definition.Prefix, record.Number, version.Name })
            .Take(FormSuggestionLimits.PerForm + 1).ToArrayAsync(ct);
        if (rows.Length == 0) return null;
        return [.. rows.Select(row => new FormRecordChainItemResponse(row.Id, row.DefinitionId, FormRecord.FormatDisplayNumber(row.Prefix, row.Number),
            row.Name, row.Id == previousId ? FormRecordChainRelation.Previous : FormRecordChainRelation.Next))];
    }

    public Task<FormRecordNavigationResponse?> FindNavigationAsync(FormRecordQuery query, Guid recordId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return FormRecordQueryFilters.Navigate(context, tenantContext.RequiredTenantId, query, recordId).SingleOrDefaultAsync(ct);
    }
}

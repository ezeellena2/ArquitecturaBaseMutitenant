using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormDocumentRecordReader(ApplicationDbContext db, ITenantContext tenant) : IFormDocumentRecordReader
{
    public Task<FormDocumentReplayRow?> FindReplayAsync(Guid recordId, CancellationToken ct) =>
        (from document in Documents()
         where document.RecordId == recordId && document.State == FormDocumentState.Confirmed && document.ReviewedByUserId != null
         join record in db.Set<FormRecord>().AsNoTracking()
             on new { document.TenantId, RecordId = document.RecordId, SourceId = (Guid?)document.Id }
             equals new { record.TenantId, RecordId = (Guid?)record.Id, SourceId = record.SourceDocumentId }
         join definition in db.Set<FormDefinition>().AsNoTracking()
             on new { record.TenantId, Id = record.DefinitionId } equals new { definition.TenantId, definition.Id }
         select new FormDocumentReplayRow(document.Inbox, document.ReviewedByUserId!.Value, document.Version, definition.Prefix, record.Number))
        .SingleOrDefaultAsync(ct);

    public Task<FormDocumentDuplicateRecordRow?> FindDuplicateAsync(FormDocument document, string? signature, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(document);
        var records = db.Set<FormRecord>().AsNoTracking().Where(record => record.VoidedAtUtc == null && record.SupersededAtUtc == null);
        return (from candidate in Documents()
                where candidate.Id != document.Id && candidate.CompanyId == document.CompanyId && candidate.RecordId != null
                    && ((document.Sha256 != null && candidate.Sha256 == document.Sha256
                            && candidate.SourceMessageId != document.SourceMessageId && candidate.SourceRow == document.SourceRow)
                        || (signature != null && candidate.DefinitionId == document.DefinitionId && candidate.DuplicateSignature == signature))
                join source in db.Set<FormRecord>().AsNoTracking()
                    on new { candidate.TenantId, Id = candidate.RecordId } equals new { source.TenantId, Id = (Guid?)source.Id }
                join record in records
                    on new { source.TenantId, source.DefinitionId, source.Number } equals new { record.TenantId, record.DefinitionId, record.Number }
                join definition in db.Set<FormDefinition>().AsNoTracking()
                    on new { record.TenantId, Id = record.DefinitionId } equals new { definition.TenantId, definition.Id }
                orderby record.SubmittedAtUtc, record.Id
                select new FormDocumentDuplicateRecordRow(candidate.Id, candidate.Inbox, definition.Id, record.Id, definition.Prefix, record.Number, record.SubmittedAtUtc))
            .FirstOrDefaultAsync(ct);
    }

    private IQueryable<FormDocument> Documents()
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<FormDocument>().AsNoTracking().Where(document => document.TenantId == tenantId);
    }
}

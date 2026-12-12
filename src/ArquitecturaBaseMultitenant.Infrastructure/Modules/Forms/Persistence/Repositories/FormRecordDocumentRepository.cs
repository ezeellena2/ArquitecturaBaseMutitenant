using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormRecordDocumentRepository(ApplicationDbContext db, ITenantContext tenant) : IFormRecordDocumentRepository
{
    public async Task<FormRecordDocument?> FindDownloadAsync(Guid formId, Guid recordId, Guid? documentId,
        IReadOnlyList<string> cultures, Guid? ownerUserId, CancellationToken ct)
    {
        var recordDocs = ForRecord(formId, recordId, ownerUserId);
        if (documentId is { } id)
        {
            var executions = recordDocs.Where(document => document.Id == id).Select(document => document.ExecutionId);
            recordDocs = recordDocs.Where(document => executions.Contains(document.ExecutionId));
        }
        return Preferred(await InCultures(recordDocs, cultures, ct), cultures);
    }

    public Task<FormRecordDocument?> FindLinkedFileAsync(Guid formId, Guid recordId, Guid fileId, Guid? ownerUserId, CancellationToken ct) =>
        ForRecord(formId, recordId, ownerUserId).SingleOrDefaultAsync(document => document.FileId == fileId, ct);

    public Task<FormRecordDocument?> FindByFileAsync(Guid fileId, CancellationToken ct) =>
        Documents().SingleOrDefaultAsync(document => document.FileId == fileId, ct);

    public async Task<FormRecordDocument?> FindAttachmentAsync(FormActionExecution notice, IReadOnlyList<string> cultures,
        CancellationToken ct) => Preferred(await InCultures(AttachmentSources(notice), cultures, ct), cultures);

    public Task<bool> HasAttachmentSourceAsync(FormActionExecution notice, CancellationToken ct) =>
        AttachmentSources(notice).AnyAsync(ct);

    // Las copias se sellan con las culturas habilitadas al armarlas: una cultura habilitada después usa su cadena de respaldo.
    private static async Task<FormRecordDocument[]> InCultures(IQueryable<FormRecordDocument> documents, IReadOnlyList<string> cultures,
        CancellationToken ct)
    {
        var codes = cultures.ToArray();
        return await documents.Where(document => codes.Contains(document.Culture))
            .OrderByDescending(document => document.CreatedAtUtc).ThenByDescending(document => document.Id).ToArrayAsync(ct);
    }

    private static FormRecordDocument? Preferred(IReadOnlyList<FormRecordDocument> documents, IReadOnlyList<string> cultures) =>
        cultures.Select(culture => documents.FirstOrDefault(document => document.Culture == culture))
            .FirstOrDefault(document => document is not null);

    private IQueryable<FormRecordDocument> AttachmentSources(FormActionExecution notice)
    {
        var predecessor = db.Set<FormActionExecution>().AsNoTracking().Where(execution => execution.TenantId == tenant.RequiredTenantId
            && execution.RecordId == notice.RecordId && execution.RuleSetId == notice.RuleSetId && execution.RuleId == notice.RuleId
            && execution.Event == notice.Event && execution.Position < notice.Position && execution.Kind == FormRuleActionKind.BuildPdf)
            .OrderByDescending(execution => execution.Position).Take(1)
            .Where(execution => execution.State == FormActionExecutionState.Done).Select(execution => execution.Id);
        return Documents().Where(document => document.RecordId == notice.RecordId && predecessor.Contains(document.ExecutionId));
    }

    public async Task<IReadOnlyList<FormRecordDocument>> ListByExecutionAsync(Guid executionId, CancellationToken ct) =>
        await Documents().Where(document => document.ExecutionId == executionId).ToArrayAsync(ct);

    public Task<Guid?> FindApproverAsync(Guid recordId, CancellationToken ct) =>
        db.Set<FormApprovalTask>().AsNoTracking().Where(task => task.TenantId == tenant.RequiredTenantId
                && task.RecordId == recordId && task.State == FormApprovalState.Approved)
            .OrderByDescending(task => task.DecidedAtUtc).ThenByDescending(task => task.Id)
            .Select(task => task.DecidedByUserId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FormRecordDocument>> ListByLocationAccountAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        return await db.Set<FormRecordDocument>().Where(document => document.TenantId == tenant.RequiredTenantId
            && document.LocationAccountId == userId).OrderBy(document => document.Id).ToArrayAsync(ct);
    }

    public void Add(FormRecordDocument document) => db.Add(document);
    public void Remove(FormRecordDocument document) => db.Remove(document);

    private IQueryable<FormRecordDocument> Documents() => db.Set<FormRecordDocument>().AsNoTracking()
        .Where(document => document.TenantId == tenant.RequiredTenantId);

    private IQueryable<FormRecordDocument> ForRecord(Guid formId, Guid recordId, Guid? ownerUserId)
    {
        var tenantId = tenant.RequiredTenantId;
        var records = db.Set<FormRecord>().Where(record => record.TenantId == tenantId && record.Id == recordId
            && record.DefinitionId == formId && (ownerUserId == null || record.RespondentUserId == ownerUserId)
            && db.Set<FormDefinition>().Any(definition => definition.TenantId == tenantId && definition.Id == formId));
        return Documents().Where(document => records.Any(record => record.Id == document.RecordId));
    }
}

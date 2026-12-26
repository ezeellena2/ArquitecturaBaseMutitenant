using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

/// <summary>Los documentos que llegan para cargar un formulario: guardarlos, tomarlos para trabajar y reconocer uno repetido.</summary>
internal sealed class FormDocumentRepository(ApplicationDbContext db, ITenantContext tenant, IFormDocumentRetentionPolicy policy, TimeProvider clock)
    : IFormDocumentRepository
{
    public Task LockSourceAsync(Guid sourceMessageId, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "forms-document-source", sourceMessageId)], ct);

    public Task LockHashAsync(string sha256, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "forms-document-sha256", sha256)], ct);

    public Task LockSignaturesAsync(IReadOnlyCollection<string> signatures, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync([.. signatures.Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).Select(signature => AdvisoryLockKeys.For(tenant.RequiredTenantId, "forms-document-signature", signature))], ct);

    public Task<Guid?> FindReceiptAsync(Guid sourceMessageId, CancellationToken ct) =>
        db.Set<FormDocument>().AsNoTracking().Where(document => document.TenantId == tenant.RequiredTenantId
            && document.SourceMessageId == sourceMessageId && document.SourceRow == null)
            .Select(document => (Guid?)document.Id).SingleOrDefaultAsync(ct);

    public Task<FormDocument?> FindSnapshotAsync(Guid id, CancellationToken ct) =>
        db.Set<FormDocument>().AsNoTracking()
            .SingleOrDefaultAsync(document => document.TenantId == tenant.RequiredTenantId && document.Id == id, ct);

    public async Task<FormDocument?> GetForUpdateAsync(Guid id, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await db.Set<FormDocument>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormDocuments" WHERE "TenantId" = {tenant.RequiredTenantId} AND "Id" = {id} FOR UPDATE
            """).ToArrayAsync(ct);
        return rows.SingleOrDefault();
    }

    public Task<FormDocumentWorkRow?> FindWorkAsync(Guid id, CancellationToken ct) => db.Set<FormDocument>().AsNoTracking()
        .Where(row => row.TenantId == tenant.RequiredTenantId && row.Id == id)
        .Select(row => new FormDocumentWorkRow(row.FileId, row.ConversationId, row.SourceMessageId, row.CompanyId, row.SenderUserId, row.SenderContactId, row.State, row.Read,
            row.DefinitionId, row.VersionId, row.ExtractionOperationId, row.LastChangedAtUtc)).SingleOrDefaultAsync(ct);

    public async Task<Guid?> FindDuplicateAsync(Guid exceptId, Guid? companyId, string sha256, CancellationToken ct) =>
        await (await RetainedAsync(ct)).Where(row => row.CompanyId == companyId
            && row.Id != exceptId && row.Sha256 == sha256 && row.DuplicateOfId == null)
            .OrderBy(row => row.ReceivedAtUtc).ThenBy(row => row.Id).Select(row => (Guid?)row.Id).FirstOrDefaultAsync(ct);

    public async Task<FormDocumentDuplicateNoticeRow?> FindOwnDuplicateNoticeAsync(Guid duplicateId, Guid? userId, Guid? contactId,
        CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        // Una propuesta vencida ya no espera a nadie, aunque la limpieza del día todavía no la haya pasado a descartada.
        var window = await WindowAsync(ct);
        return await (from document in db.Set<FormDocument>().AsNoTracking()
                      join record in db.Set<FormRecord>().AsNoTracking().Where(row => row.TenantId == tenantId)
                          on document.RecordId equals (Guid?)record.Id into records
                      from record in records.DefaultIfEmpty()
                      join form in db.Set<FormDefinition>().AsNoTracking().Where(row => row.TenantId == tenantId)
                          on document.DefinitionId equals (Guid?)form.Id into forms
                      from form in forms.DefaultIfEmpty()
                      where document.TenantId == tenantId && document.Id == duplicateId && (userId != null || contactId != null)
                          && document.SenderUserId == userId && document.SenderContactId == contactId
                      select new FormDocumentDuplicateNoticeRow(document.ReceivedAtUtc,
                          document.State == FormDocumentState.Proposed && document.ExpiresAtUtc <= window.ProposalCutoff ? FormDocumentState.Discarded : document.State,
                          form == null ? null : form.Prefix, record == null ? null : record.Number, record == null ? null : record.SubmittedAtUtc)).SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyDictionary<string, Guid>> ListSignaturesAsync(Guid definitionId, Guid? companyId, Guid excludedId,
        IReadOnlyCollection<string> signatures, CancellationToken ct)
    {
        if (signatures.Count == 0) return new Dictionary<string, Guid>(StringComparer.Ordinal);
        var rows = await (await RetainedAsync(ct)).Where(row =>
            row.DefinitionId == definitionId && row.CompanyId == companyId && row.Id != excludedId && row.DuplicateOfId == null &&
            row.DuplicateSignature != null && signatures.Contains(row.DuplicateSignature))
            .OrderBy(row => row.ReceivedAtUtc).ThenBy(row => row.Id).Select(row => new { row.DuplicateSignature, row.Id }).ToArrayAsync(ct);
        return rows.GroupBy(row => row.DuplicateSignature!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<FormDocument>> ListBySenderForUpdateAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        return await db.Set<FormDocument>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormDocuments" WHERE "TenantId" = {tenant.RequiredTenantId} AND "SenderUserId" = {userId}
            ORDER BY "FileId", "Id" FOR UPDATE
            """).ToArrayAsync(ct);
    }

    public void Add(FormDocument document) => db.Add(document);
    public void Remove(FormDocument document) => db.Remove(document);

    /// <summary>Lo vencido no cuenta como repetido aunque la limpieza del día todavía no haya pasado: nadie puede abrirlo.</summary>
    private async Task<IQueryable<FormDocument>> RetainedAsync(CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (await WindowAsync(ct)).Retained(db.Set<FormDocument>().AsNoTracking().Where(row => row.TenantId == tenantId));
    }

    private async Task<FormDocumentWindow> WindowAsync(CancellationToken ct) =>
        new(await policy.EffectiveDocumentLimitsAsync(ct), clock.GetUtcNow().UtcDateTime);
}

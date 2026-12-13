using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormDocumentReviewReader(ApplicationDbContext db, ITenantContext tenant) : IFormDocumentReviewReader
{
    public Task<Guid?> FindReviewerAsync(Guid documentId, CancellationToken ct) =>
        Documents(documentId).Select(document => document.ReviewedByUserId).SingleOrDefaultAsync(ct);

    public Task<FormDocumentReviewRow?> FindAsync(Guid documentId, CancellationToken ct) =>
        (from document in Documents(documentId)
         join file in db.Set<StoredFile>().AsNoTracking().Where(file => file.ReleasedAtUtc == null)
             on new { document.TenantId, Id = document.FileId } equals new { file.TenantId, file.Id }
         select new FormDocumentReviewRow(document.Id, document.Inbox, file.FileName, document.ReviewedByUserId, document.ReviewedAtUtc,
             document.State == FormDocumentState.AutoLoaded ? document.LastChangedAtUtc : null))
        .SingleOrDefaultAsync(ct);

    private IQueryable<FormDocument> Documents(Guid documentId)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<FormDocument>().AsNoTracking().Where(document => document.TenantId == tenantId && document.Id == documentId);
    }
}

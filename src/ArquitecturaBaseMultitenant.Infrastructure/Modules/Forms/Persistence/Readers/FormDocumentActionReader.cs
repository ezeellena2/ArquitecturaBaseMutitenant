using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormDocumentActionReader(ApplicationDbContext context, ITenantContext tenant,
    IStructuredInboxAccess inboxes) : IFormDocumentActionReader
{
    public async Task<FormDocumentActionTargetRow?> FindAsync(Guid id, bool record, CancellationToken ct)
    {
        var pending = await PendingAsync(record, id, ct);
        return await pending.SingleOrDefaultAsync(ct);
    }

    public async Task<FormDocumentActionTargetRow?> FindNamedAsync(string name, bool record, CancellationToken ct)
    {
        // Los nombres de archivo se descifran al leer. Con más de una página no se puede asegurar unicidad por nombre.
        var pending = await PendingAsync(record, null, ct);
        var candidates = await pending.Take(PagedRequest.MaxPageSize + 1).ToListAsync(ct);
        if (candidates.Count > PagedRequest.MaxPageSize) return null;
        var matches = candidates.Where(row => string.Equals(row.Label, name, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private async Task<IQueryable<FormDocumentActionTargetRow>> PendingAsync(bool record, Guid? id, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var internalInbox = await inboxes.CanAttendAsync(StructuredConversationInbox.Internal, ct);
        var customerInbox = await inboxes.CanAttendAsync(StructuredConversationInbox.Customers, ct);
        var documents = context.Set<FormDocument>().AsNoTracking()
            .Where(document => document.TenantId == tenantId && document.RecordId == null &&
                (internalInbox && document.Inbox == FormDocumentInbox.Internal || customerInbox && document.Inbox == FormDocumentInbox.Customers));
        if (id is { } documentId) documents = documents.Where(document => document.Id == documentId);
        documents = record ? documents.Where(document => document.State == FormDocumentState.Proposed && document.VersionId != null)
            : documents.Where(document => document.State == FormDocumentState.Proposed || document.State == FormDocumentState.Unclassified);
        return from document in documents
               join file in context.Set<StoredFile>().AsNoTracking().Where(file => file.TenantId == tenantId && file.ReleasedAtUtc == null)
                   on document.FileId equals file.Id
               orderby document.Id
               select new FormDocumentActionTargetRow(document.Id, file.FileName, document.Version);
    }
}

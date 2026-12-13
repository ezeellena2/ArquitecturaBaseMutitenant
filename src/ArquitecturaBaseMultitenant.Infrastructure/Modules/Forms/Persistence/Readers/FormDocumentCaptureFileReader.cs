using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormDocumentCaptureFileReader(ApplicationDbContext context, ITenantContext tenant) : IFormDocumentCaptureFileReader
{
    public Task<FormDocumentCaptureFileRow?> FindAsync(Guid documentId, Guid fileId, Guid fieldId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (from link in context.Set<StoredFileLink>().AsNoTracking()
                where link.TenantId == tenantId && link.Use == FormDocument.FileUse && link.ResourceId == documentId && link.FileId == fileId
                join file in context.Set<StoredFile>().AsNoTracking()
                    on new { link.TenantId, link.FileId } equals new { file.TenantId, FileId = file.Id }
                where file.ReleasedAtUtc == null
                select new FormDocumentCaptureFileRow(file.Id, fieldId, file.FileName, file.MediaType, file.ByteLength, file.ThumbnailKey != null))
            .SingleOrDefaultAsync(ct);
    }
}

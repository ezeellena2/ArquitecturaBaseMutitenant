using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormRecordFileReader(ApplicationDbContext context, ITenantContext tenant) : IFormRecordFileReader
{
    public async Task<IReadOnlyList<FormRecordFileFingerprintRow>> ListFingerprintsAsync(Guid recordId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await (
            from link in context.Set<FormRecordFile>().AsNoTracking()
            where link.TenantId == tenantId && link.RecordId == recordId
            join file in context.Set<StoredFile>().AsNoTracking()
                on new { link.TenantId, Id = link.FileId } equals new { file.TenantId, file.Id }
            select new FormRecordFileFingerprintRow(link.FieldId, link.Position, file.Sha256, file.FileName, file.ByteLength, file.StorageKey))
            .ToListAsync(ct);
    }
}

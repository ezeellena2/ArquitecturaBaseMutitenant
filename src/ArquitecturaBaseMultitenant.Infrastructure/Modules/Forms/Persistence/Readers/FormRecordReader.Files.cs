using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed partial class FormRecordReader
{
    public Task<bool> HasFilesAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var links = FormRecordQueryFilters.Files(context, tenantId);
        return context.Set<FormRecord>().AsNoTracking()
            .AnyAsync(record => record.TenantId == tenantId && record.DefinitionId == formId
                && links.Any(link => link.RecordId == record.Id), ct);
    }

    public Task<IReadOnlyList<FormRecordFileRow>> ListCardFilesAsync(Guid[] recordIds, CancellationToken ct) =>
        recordIds.Length == 0
            ? Task.FromResult<IReadOnlyList<FormRecordFileRow>>([])
            : FilesAsync(tenantContext.RequiredTenantId, recordIds, ct);

    // Estos ids ya fueron filtrados por formulario, alcance y versiones. De Storage solo salen metadatos del vínculo.
    private async Task<IReadOnlyList<FormRecordFileRow>> FilesAsync(Guid tenantId, Guid[] recordIds, CancellationToken ct) =>
        await (
            from link in FormRecordQueryFilters.Files(context, tenantId)
            where recordIds.Contains(link.RecordId)
            join file in context.Set<StoredFile>().AsNoTracking()
                on new { link.TenantId, Id = link.FileId } equals new { file.TenantId, file.Id }
            where file.ReleasedAtUtc == null
            select new FormRecordFileRow(link.RecordId, link.FieldId, link.Position, file.Id, file.FileName, file.MediaType,
                file.ByteLength, file.ThumbnailKey != null)
            { IsDocumentOriginal = file.Use != StructuredAnswerRules.RecordFileUse })
            .ToListAsync(ct);
}

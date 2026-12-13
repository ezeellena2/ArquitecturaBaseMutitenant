using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormAutoLoadHistoryReader(ApplicationDbContext db, ITenantContext tenant) : IFormAutoLoadHistoryReader
{
    public async Task<IReadOnlyList<bool>> LatestManualCorrectionsAsync(Guid definitionId, Guid versionId, Guid[] fields, int limit, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var latest = db.Set<FormDocument>().AsNoTracking()
            .Where(document => document.TenantId == tenantId && document.DefinitionId == definitionId && document.VersionId == versionId
                && document.State == FormDocumentState.Confirmed && document.ReviewedByUserId != null && document.ReviewedAtUtc != null)
            .OrderByDescending(document => document.ReviewedAtUtc).ThenByDescending(document => document.Id)
            .Take(limit).Select(document => new { document.TenantId, document.Id, document.RecordId });

        // La muestra se fija antes de consultar correcciones. No filtramos ni reemplazamos una confirmación corregida.
        var records = db.Set<FormRecord>().AsNoTracking();
        var corrections = db.Set<FormDocumentCorrection>().AsNoTracking();
        return await latest.Select(document =>
            !records.Any(record => record.TenantId == document.TenantId && record.Id == document.RecordId
                && record.VoidedAtUtc == null && record.SupersededAtUtc == null)
            || corrections.Any(correction => correction.TenantId == document.TenantId && correction.DocumentId == document.Id
                && fields.Contains(correction.FieldId)))
            .ToArrayAsync(ct);
    }
}

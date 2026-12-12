using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormTemplateSuggestionReader(ApplicationDbContext db, ITenantContext tenant) : IFormTemplateSuggestionReader
{
    public Task<string?> FindSnapshotAsync(Guid templateId, int version, CancellationToken ct) =>
        db.Set<FormTemplateVersion>().AsNoTracking().Where(row => row.TemplateId == templateId && row.Number == version)
            .Select(row => row.Snapshot).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FormSuggestedOptionRow>> ListOptionsAsync(
        IReadOnlyCollection<FormSuggestionOptionKey> keys, CancellationToken ct)
    {
        if (keys.Count == 0) return [];
        var tenantId = tenant.RequiredTenantId;
        Guid[] catalogs = [.. keys.Select(key => key.CatalogId)];
        string[] codes = [.. keys.Select(key => key.Code)];
        return await db.Database.SqlQuery<FormSuggestedOptionRow>($"""
            SELECT item."CatalogId", item."CodeNormalized" AS "Code", item."Id",
                item."Text" AS "Label", (item."IsActive" AND catalog."IsActive") AS "Available"
            FROM unnest({catalogs}, {codes}) AS wanted("CatalogId", "Code")
            JOIN tenant."FormCatalogItems" AS item ON item."TenantId" = {tenantId}
                AND item."CatalogId" = wanted."CatalogId" AND item."CodeNormalized" = wanted."Code"
            JOIN tenant."FormCatalogs" AS catalog ON catalog."TenantId" = item."TenantId" AND catalog."Id" = item."CatalogId"
            """).ToListAsync(ct);
    }
}

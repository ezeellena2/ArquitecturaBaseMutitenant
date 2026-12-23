using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Versión, contador y evidencias indexadas en la misma lectura, sin proyectar datos de las dependencias.</summary>
internal sealed class FormCatalogDeletionReader(ApplicationDbContext context, ITenantContext tenant,
    IHostEnvironment environment) : IFormCatalogDeletionReader
{
    public Task<FormCatalogDeletionRow?> FindAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        // La revisión local no acredita traslados operativos. Solo Development admite esta prueba.
        var development = environment.IsDevelopment();
        var continuous = context.Database.SqlQuery<Guid>($"""
            SELECT "CatalogId" AS "Value" FROM tenant."FormCatalogHistoryKeys"
            WHERE "TenantId" = {tenantId} AND NOT "IsOption" AND "ReferenceId" = {catalogId}
                AND "CaptureRevision" = tenant.catalog_capture_revision()
            """);
        return context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && catalog.Id == catalogId)
            .Select(catalog => new FormCatalogDeletionRow(catalog.Version, catalog.Source, catalog.ProposalState, catalog.OptionCount,
                context.Set<FormCatalogUse>().Any(mark => mark.TenantId == tenantId && mark.CatalogId == catalog.Id)
                || context.Set<FormCatalogUsageReference>().Any(use => use.TenantId == tenantId && use.CatalogId == catalog.Id)
                || context.Set<FormPersonDataDefinition>().Any(data => data.TenantId == tenantId && data.CatalogId == catalog.Id)
                || context.Set<FormRecordValue>().Any(value => value.TenantId == tenantId && value.CatalogId == catalog.Id)
                || context.Set<FormRecordRowValue>().Any(row => row.TenantId == tenantId && row.CatalogId == catalog.Id),
                development && continuous.Contains(catalog.Id)))
            .SingleOrDefaultAsync(ct);
    }
}

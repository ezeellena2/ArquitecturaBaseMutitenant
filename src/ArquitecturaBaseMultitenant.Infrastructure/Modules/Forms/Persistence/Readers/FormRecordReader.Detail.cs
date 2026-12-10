using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// El detalle de una respuesta y su lugar en la planilla (E15, B7): la respuesta sale de las mismas versiones fijas del pedido que la
/// planilla, y la navegación, de <see cref="FormRecordQueryFilters.Navigate"/>, con los mismos filtros y la misma clave de orden.
/// </summary>
internal sealed partial class FormRecordReader
{
    public async Task<FormRecordDetailRow?> FindAsync(FormRecordQuery query, Guid recordId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var tenantId = tenantContext.RequiredTenantId;
        var found = await (from record in FormRecordQueryFilters.Records(context, tenantId, query)
                           where record.Id == recordId
                           join version in context.Set<FormVersion>().AsNoTracking().Where(version => version.TenantId == tenantId)
                               on record.VersionId equals version.Id
                           select new { Record = record, version.TitlesJson })
            .SingleOrDefaultAsync(ct);
        if (found is null) return null;

        var values = await ValuesAsync(tenantId, [recordId], ct);
        return new FormRecordDetailRow(ToPageRow(found.Record), found.Record.SourceKey, found.TitlesJson, values)
        {
            Files = await FilesAsync(tenantId, [recordId], ct),
            ItemValues = values.Any(value => value.Type == FormQuestionType.Rows)
                ? await ListRowValuesByRecordIdsAsync(tenantId, [recordId], ct)
                : [],
        };
    }

    public Task<FormRecordNavigationResponse?> FindNavigationAsync(FormRecordQuery query, Guid recordId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        return FormRecordQueryFilters.Navigate(context, tenantContext.RequiredTenantId, query, recordId).SingleOrDefaultAsync(ct);
    }
}

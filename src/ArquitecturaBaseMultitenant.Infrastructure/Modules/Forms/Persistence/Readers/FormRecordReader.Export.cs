using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// El Excel de las respuestas (E15, B8): los ids salen una sola vez de <see cref="FormRecordQueryFilters"/>, con los filtros y el
/// orden de la planilla, y cada lote se lee por id dentro de las versiones fijas del pedido, sin repetir la consulta por página.
/// </summary>
internal sealed partial class FormRecordReader
{
    public async Task<IReadOnlyList<FormRecordExportIdRow>> ListExportIdsAsync(FormRecordQuery query, int limit, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (query.VersionIds.Count == 0) return [];

        var tenantId = tenantContext.RequiredTenantId;
        return await FormRecordQueryFilters.Filter(context, tenantId, query)
            .Order(context, tenantId, query.Sort)
            .Select(record => new FormRecordExportIdRow(record.Id, record.RespondentKind))
            .Take(limit)
            .ToListAsync(ct);
    }

    public async Task<FormRecordExportBatchResponse> ListExportBatchAsync(FormRecordQuery query, IReadOnlyList<Guid> recordIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(recordIds);
        if (recordIds.Count == 0 || query.VersionIds.Count == 0) return new FormRecordExportBatchResponse([], []);

        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. recordIds];
        var rows = await FormRecordQueryFilters.Records(context, tenantId, query)
            .Where(record => ids.Contains(record.Id))
            .Select(PageRow)
            .ToListAsync(ct);
        if (rows.Count == 0) return new FormRecordExportBatchResponse([], []);

        Guid[] matchedIds = [.. rows.Select(row => row.Id)];
        return new FormRecordExportBatchResponse(rows, await ValuesAsync(tenantId, matchedIds, ct))
        {
            Files = await FilesAsync(tenantId, matchedIds, ct),
        };
    }
}

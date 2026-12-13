using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// El Excel de las respuestas (E15, B8): los ids salen una sola vez de <see cref="FormRecordQueryFilters"/>, con los filtros y el
/// orden de la planilla, y cada lote se lee por id dentro de las versiones fijas del pedido, sin repetir la consulta por página.
/// </summary>
internal sealed partial class FormRecordReader
{
    public async Task<IReadOnlyList<FormRecordExportIdRow>> ListExportIdsAsync(FormRecordQuery query, int limit,
        IReadOnlyList<Guid> blockIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(blockIds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        if (query.VersionIds.Count == 0) return [];

        var tenantId = tenantContext.RequiredTenantId;
        var records = FormRecordQueryFilters.Filter(context, tenantId, query)
            .Order(context, tenantId, query)
            .Take(limit);
        if (blockIds.Count == 0)
            return await records.Select(record => new FormRecordExportIdRow(record.Id, record.RespondentKind, 0)).ToListAsync(ct);

        Guid[] blocks = [.. blockIds];
        var counts = FormRecordQueryFilters.Values(context, tenantId)
            .Where(value => value.Type == FormQuestionType.Rows && blocks.Contains(value.FieldId));
        return await records.Select(record => new FormRecordExportIdRow(record.Id, record.RespondentKind,
            counts.Where(value => value.RecordId == record.Id).Max(value => (int?)value.NumberValue) ?? 0))
            .ToListAsync(ct);
    }

    public async Task<FormRecordExportBatchResponse> ListExportBatchAsync(FormRecordQuery query, IReadOnlyList<Guid> recordIds,
        bool withItems, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(recordIds);
        if (recordIds.Count == 0 || query.VersionIds.Count == 0) return new FormRecordExportBatchResponse([], []);

        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. recordIds];
        // Los ids salen de la lista del comienzo: una respuesta corregida mientras tanto sale como estaba, y no falta en el archivo.
        var rows = await FormRecordQueryFilters.Records(context, tenantId, query, includeSuperseded: true)
            .Where(record => ids.Contains(record.Id))
            .Select(PageRow(tenantId, query.DefinitionId))
            .ToListAsync(ct);
        if (rows.Count == 0) return new FormRecordExportBatchResponse([], []);

        Guid[] matchedIds = [.. rows.Select(row => row.Id)];
        return new FormRecordExportBatchResponse(rows, await ValuesAsync(tenantId, matchedIds, ct))
        {
            Files = await FilesAsync(tenantId, matchedIds, ct),
            ItemValues = withItems ? await ListRowValuesByRecordIdsAsync(tenantId, matchedIds, ct) : [],
        };
    }
}

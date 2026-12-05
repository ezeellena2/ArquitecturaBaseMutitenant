using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma la lista de formularios de quien diseña (E15, B10): con <c>formrecords.read</c>, con la cantidad y la última respuesta de
/// cada uno; sin ese permiso, como en la E14 (79).
/// </summary>
internal sealed class FormListBuilder(IFormReader reader, IPermissionService permissions, ICurrentUser user)
{
    public async Task<PagedResult<FormSummaryResponse>> BuildAsync(ListFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await CanReadRecordsAsync(ct)) return await reader.ListAsync(request, ct);

        // Sin formrecords.read la lista sigue como en la E14 (79): sin la cantidad ni la última respuesta, y un orden por respuestas
        // vuelve al de siempre, como «Lo usan» en los catálogos, para que el orden tampoco deje ver los conteos.
        var effective = FormListSortFields.IsRecordSort(SortDescriptor.Parse(request.Sort)) ? request with { Sort = null } : request;
        var page = await reader.ListAsync(effective, ct);
        return page.Map(form => form with { RecordCount = null, LastRecord = null });
    }

    private Task<bool> CanReadRecordsAsync(CancellationToken ct) => user.UserId is { } me
        ? permissions.HasPermissionAsync(me, Permissions.Forms.RecordsRead, ct)
        : Task.FromResult(false);
}

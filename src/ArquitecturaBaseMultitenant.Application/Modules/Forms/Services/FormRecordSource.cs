using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Adaptador de <see cref="IStructuredRecordSource"/> que resuelve por lote las tarjetas de respuestas capturadas para la conversación
/// (E14, §6.8, §7 y B10), omitiendo los valores cuando quien consulta no tiene <c>formrecords.read</c>.
/// </summary>
internal sealed class FormRecordSource(
    IFormReader formReader,
    FormRecordCardBuilder cardBuilder,
    ICurrentUser currentUser,
    IPermissionService permissions) : IStructuredRecordSource
{
    public async Task<IReadOnlyList<StructuredRecordCard>> ReadAsync(
        IReadOnlyCollection<Guid> recordIds,
        string culture,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recordIds);
        if (recordIds.Count == 0)
        {
            return [];
        }

        var canReadValues = currentUser.UserId is { } viewerId
            && await permissions.HasPermissionAsync(viewerId, Permissions.Forms.RecordsRead, ct);
        var snapshots = await formReader.ListRecordsByIdsAsync(recordIds, ct);
        if (snapshots.Count == 0)
        {
            return [];
        }

        return await cardBuilder.BuildCardsAsync(snapshots, canReadValues, culture, ct);
    }
}

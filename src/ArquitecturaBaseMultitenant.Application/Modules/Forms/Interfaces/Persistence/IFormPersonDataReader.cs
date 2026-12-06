using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Lee los datos de las personas de la organización activa (E16): el listado con «Lo usan» y cuántas personas tienen cada uno, el
/// uso de un dato por los filtros según quien lo recibe del borrador y de la versión activa de los formularios, y los catálogos que
/// pueden ser su fuente.
/// </summary>
public interface IFormPersonDataReader
{
    /// <summary>
    /// El listado paginado, con búsqueda por el nombre o la clave y, sin orden pedido, en su posición. <c>UsedBy</c> trae siempre
    /// los nombres (hasta <see cref="FormPersonDataLimits.MaxUsedByNames"/>): quien no tiene <c>forms.read</c> no los recibe, y lo
    /// decide el servicio.
    /// </summary>
    Task<PagedResult<FormPersonDataRow>> ListAsync(ListFormPersonDataRequest request, CancellationToken ct);

    /// <summary>La fila de un dato de la organización, como en el listado; <c>null</c> si es ajeno o no existe.</summary>
    Task<FormPersonDataRow?> FindAsync(Guid personDataId, CancellationToken ct);

    /// <summary>
    /// Las preguntas que filtran con el dato según quien lo recibe, en el borrador y en la versión activa de cada formulario, por el
    /// nombre del formulario y primero el borrador; hasta <paramref name="max"/>.
    /// </summary>
    Task<IReadOnlyList<FormCatalogFieldUsage>> ListUsagesAsync(Guid personDataId, int max, CancellationToken ct);

    /// <summary>Cuántas personas tienen un valor del dato: las que pierden su valor si cambia el tipo o la fuente.</summary>
    Task<int> CountValuesAsync(Guid personDataId, CancellationToken ct);

    /// <summary>Los catálogos a mano activos de la organización, por nombre y con sus opciones activas (precisión 2).</summary>
    Task<PagedResult<FormPersonDataCatalogRow>> ListCatalogsAsync(ListFormPersonDataLookupsRequest request, CancellationToken ct);
}

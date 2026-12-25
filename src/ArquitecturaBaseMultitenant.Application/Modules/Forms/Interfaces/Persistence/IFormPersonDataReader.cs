using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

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
    Task<IReadOnlyList<FormPersonDataUsageRow>> ListUsagesAsync(Guid personDataId, int max, CancellationToken ct);

    /// <summary>Cuántas personas tienen un valor del dato: las que pierden su valor si cambia el tipo o la fuente.</summary>
    Task<int> CountValuesAsync(Guid personDataId, CancellationToken ct);

    /// <summary>Los catálogos a mano activos de la organización, por nombre y con sus opciones activas (precisión 2).</summary>
    Task<PagedResult<FormPersonDataCatalogRow>> ListCatalogsAsync(ListFormPersonDataLookupsRequest request, CancellationToken ct);

    /// <summary>
    /// Los datos activos de tipo catálogo, en su posición y con búsqueda por el nombre, con su fuente: el «Dato de la persona» de
    /// un filtro según quien lo recibe (B12).
    /// </summary>
    Task<PagedResult<FormPersonDataOptionRow>> ListOptionsAsync(ListFormPersonDataLookupsRequest request, CancellationToken ct);

    /// <summary>Los datos activos de la organización, en su posición: las columnas de la tabla de valores y la pestaña «Datos».</summary>
    Task<IReadOnlyList<FormPersonDataActiveRow>> ListActiveAsync(CancellationToken ct);

    /// <summary>
    /// La tabla de valores (B4): las personas que lista Usuarios, sin correos ni las que se fueron, con su estado a
    /// <paramref name="nowUtc"/>, la búsqueda por el nombre y el orden en SQL, por la persona o por el dato
    /// <see cref="ListFormPersonDataValuesRequest.SortAttributeId"/> de <paramref name="active"/> (un texto por su valor y uno de
    /// catálogo por el texto de su opción), con lo vacío al final y el desempate por la persona (264). Trae los valores de los datos
    /// de <paramref name="active"/>.
    /// </summary>
    Task<PagedResult<FormPersonDataValuesRow>> ListValuesAsync(ListFormPersonDataValuesRequest request,
        IReadOnlyList<FormPersonDataActiveRow> active, DateTime nowUtc, CancellationToken ct);

    /// <summary>
    /// La pestaña «Datos» de una persona: los datos de <paramref name="active"/>, sus valores y la versión de su fila; <c>null</c>
    /// si no es una persona que lista Usuarios en la organización (ajena, quitada o una invitación revocada).
    /// </summary>
    Task<FormMemberPersonDataResponse?> FindMemberAsync(Guid memberId, IReadOnlyList<FormPersonDataActiveRow> active, CancellationToken ct);

    /// <summary>Si es una persona que lista Usuarios en la organización: la única a la que se le cargan valores.</summary>
    Task<bool> IsMemberAsync(Guid memberId, CancellationToken ct);

    /// <summary>
    /// Los valores del miembro real de quien recibe un formulario (B8): la membresía activa de esa cuenta en la organización, por la
    /// identidad de cada dato. Vacío si la cuenta no es un miembro activo o no tiene valores.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> ListRecipientValuesAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Los valores de una persona de la organización por su membresía (B9, la persona de ejemplo de «Como si lo recibiera»), por la
    /// identidad de cada dato. Vacío si no tiene fila o es ajena: quien llama ya comprobó que es de la organización.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> ListMemberValuesAsync(Guid memberId, CancellationToken ct);

    /// <summary>
    /// De <paramref name="memberIds"/>, las personas que tienen algún valor cargado, también el de un dato dado de baja, que lo conserva
    /// para cuando vuelva. La fila sin ninguno que queda al vaciarle los datos no cuenta.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListMembersWithValuesAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct);

    /// <summary>
    /// Cuenta las opciones de una pregunta filtrada en SQL (B9, precisión 7), la misma cuenta que los avisos de publicar: sin campos
    /// según quien lo recibe, cuántas opciones activas dejan los filtros fijos; con ellos, el máximo por persona entre las combinaciones
    /// de valores que tienen las personas activas con <c>formrecords.create</c>, y cuántas de esas personas no tienen cada dato. No
    /// escribe ni toma bloqueos.
    /// </summary>
    Task<FormOfferOptionCounts> CountOfferOptionsAsync(FormOfferOptionCountQuery query, CancellationToken ct);

    /// <summary>
    /// De <paramref name="itemIds"/>, las opciones de <paramref name="catalogId"/> que tiene alguna persona en sus datos (E16, 129): el
    /// valor de un dato que elige de ese catálogo, también de uno dado de baja, que conserva sus valores para cuando vuelva.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListCatalogItemsHeldAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>
    /// Las opciones activas de la fuente de un dato, en su orden y con búsqueda por el texto: solo su identidad y su texto, sin el
    /// detalle ni los valores de sus campos, así no concede <c>formcatalogs.read</c>.
    /// </summary>
    Task<PagedResult<FormPersonDataChoiceRow>> ListChoicesAsync(Guid catalogId, ListFormPersonDataLookupsRequest request,
        CancellationToken ct);
}

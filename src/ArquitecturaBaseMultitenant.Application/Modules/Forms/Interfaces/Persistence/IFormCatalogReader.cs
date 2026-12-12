using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Las lecturas de los catálogos de la organización activa, sin transacción ni seguimiento.</summary>
public interface IFormCatalogReader
{
    /// <summary>
    /// El listado, con orden estable (264). <c>optionsCount</c> ordena por las opciones de uno a mano, y los demás quedan al
    /// final; <c>status</c>, por activo y usable, no usable (igual que <c>FormCatalog.UnusableReason</c>) y dado de baja.
    /// <paramref name="contactsChannelAvailable"/> entra resuelto para los catálogos de contactos.
    /// </summary>
    Task<PagedResult<FormCatalogStoredRow>> ListAsync(ListFormCatalogsRequest request, bool contactsChannelAvailable,
        CancellationToken ct);

    /// <summary>Solo lo que dice el resumen del listado: todos y los activos (262).</summary>
    Task<FormCatalogFilterCountsResponse> CountFiltersAsync(CancellationToken ct);

    Task<FormCatalogStoredRow?> FindAsync(Guid catalogId, CancellationToken ct);

    /// <summary>Los catálogos referenciados en una carga web, con la presentación si es de opciones manuales.</summary>
    Task<IReadOnlyList<FormEntryCatalogRow>> ListEntryCatalogsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct);

    /// <summary>El total y, si hay una sola opción, los campos pedidos de esa opción, agrupados por filtro de catálogo.</summary>
    Task<IReadOnlyList<FormEntryCatalogOptionsRow>> SummarizeEntryCatalogsAsync(IReadOnlyCollection<FormEntryCatalogOptionsQuery> queries,
        CancellationToken ct);

    /// <summary>
    /// Los campos y la presentación guardados de un catálogo, con cuántas opciones tienen un valor de cada clave (E13): un solo
    /// <c>GROUP BY</c>, que un texto vacío no cuenta. <c>null</c> si el catálogo no es de la organización.
    /// </summary>
    Task<FormCatalogFieldsRow?> FindFieldsAsync(Guid catalogId, CancellationToken ct);

    /// <summary>
    /// Los campos y la presentación guardados, sin contar valores: lo que arma el título y la descripción de una página de opciones
    /// (E13). <c>null</c> si el catálogo no es de la organización.
    /// </summary>
    Task<FormCatalogPresentationRow?> FindPresentationAsync(Guid catalogId, CancellationToken ct);

    /// <summary>Los catálogos de la organización con esos ids, con su nombre, su origen y su estado: las fuentes de los campos (111).</summary>
    Task<IReadOnlyList<FormCatalogFieldSourceRow>> ListFieldSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct);

    /// <summary>Campos y estado de las opciones referenciadas por condiciones y fórmulas, en lote y dentro de la organización.</summary>
    Task<IReadOnlyList<FormCatalogLogicRow>> ListLogicReferencesAsync(IReadOnlyCollection<Guid> catalogIds,
        IReadOnlyCollection<Guid> optionIds, CancellationToken ct);

    /// <summary>Las opciones de un catálogo a mano, por posición, con el aviso del texto repetido.</summary>
    Task<PagedResult<FormCatalogItemRow>> ListItemsAsync(Guid catalogId, ListFormCatalogItemsRequest request, CancellationToken ct);

    /// <summary>
    /// Un lote de opciones, activas y dadas de baja, por posición y después de <paramref name="afterPosition"/>: exportar y revisar
    /// un reemplazo leen en lotes, sin traer las 10.000 de una vez.
    /// </summary>
    Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct);

    /// <summary>
    /// Un lote de opciones activas, por posición y después de <paramref name="afterPosition"/>, con solo las claves de
    /// <paramref name="fieldKeys"/> en los valores de sus campos (o <c>"{}"</c> si no pide ninguna), sin traer el jsonb entero: lo
    /// que revisa qué no entra en WhatsApp (<c>presentationIssues</c>, E13), en lotes de 500.
    /// </summary>
    Task<IReadOnlyList<FormCatalogStoredItemRow>> ListActiveItemBatchAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys,
        int? afterPosition, int take, CancellationToken ct);

    /// <summary>
    /// Como <see cref="ListActiveItemBatchAsync"/> desde la primera, solo con las opciones cuyos campos contienen
    /// <paramref name="match"/>, un objeto JSON de clave a valor (<c>FieldValuesJson @&gt;</c>, con su índice GIN): la oferta filtrada
    /// por destinatario (E16), que filtra en la base antes del tope y lee una fila más, nunca el catálogo entero.
    /// </summary>
    Task<IReadOnlyList<FormCatalogStoredItemRow>> ListMatchingActiveItemBatchAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys,
        string match, int take, CancellationToken ct);

    /// <summary>Opciones activas para cargar en la app, filtradas por búsqueda y por destinatario antes de paginar.</summary>
    Task<PagedResult<FormCatalogStoredItemRow>> ListEntryOptionsAsync(Guid catalogId, IReadOnlyCollection<string> fieldKeys,
        string? match, PagedRequest page, CancellationToken ct);

    /// <summary>Las opciones del catálogo con esos ids, sin las de otro: lo que vuelve a leer una propuesta guardada (ADR 0068 §9).</summary>
    Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>
    /// Las opciones de una fuente con esos ids, activas y dadas de baja, sin su detalle ni los valores de sus campos: lo que resuelve,
    /// muestra u ordena el valor de un campo «De un catálogo» (E13).
    /// </summary>
    Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByIdsAsync(Guid catalogId, IReadOnlyCollection<Guid> optionIds, CancellationToken ct);

    /// <summary>Identidad, catálogo y texto de las opciones indicadas, activas o dadas de baja, en un lote entre fuentes.</summary>
    Task<IReadOnlyList<FormCatalogOptionTextRow>> ListOptionTextsByIdsAsync(IReadOnlyCollection<Guid> catalogIds,
        IReadOnlyCollection<Guid> optionIds, CancellationToken ct);

    /// <summary>Opciones activas ya elegidas, con los valores necesarios para verificar el filtro al abrir una corrección.</summary>
    Task<IReadOnlyList<FormCorrectionCatalogOptionRow>> ListCorrectionOptionsAsync(Guid[] catalogIds, Guid[] optionIds, CancellationToken ct);

    /// <summary>
    /// Un lote de las opciones de una fuente, activas y dadas de baja, por posición y después de <paramref name="afterPosition"/>, sin
    /// su detalle ni los valores de sus campos: lo que importa y exporta un campo «De un catálogo» (E13) cuando el archivo nombra
    /// tantas que leer la fuente entera cuesta menos que buscarlas.
    /// </summary>
    Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionBatchAsync(Guid catalogId, int? afterPosition, int take, CancellationToken ct);

    /// <summary>
    /// Las opciones de una fuente, activas y dadas de baja, con alguno de esos códigos normalizados, sin su detalle ni los valores de
    /// sus campos: lo que importa y exporta un campo «De un catálogo» (E13) sin recorrer la fuente.
    /// </summary>
    Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes,
        CancellationToken ct);

    /// <summary>
    /// Las opciones activas de una fuente cuyo texto normalizado (<c>FormCatalogItem.NormalizeCode</c>) es alguna de esas claves, sin
    /// su detalle ni los valores de sus campos: hasta dos por cada forma exacta de escribir el texto, que alcanzan para saber si un
    /// texto nombra una sola. Compara en mayúsculas, así no pierde ninguna de las que la clave nombra (un «µ» o una «ſ» no vuelven
    /// iguales en minúsculas), y puede traer de más alguna que solo se le parece (una «ß» y «ss»): quien decide las agrupa por su
    /// clave. Recorre solo las opciones de esa fuente, con el índice del catálogo, una vez por llamada (E13).
    /// </summary>
    Task<IReadOnlyList<FormCatalogOptionRow>> ListOptionsByTextsAsync(Guid catalogId, IReadOnlyCollection<string> normalizedTexts,
        CancellationToken ct);

    /// <summary>Las opciones del catálogo que tienen guardado alguno de esos códigos normalizados: lo que revisa lo pegado.</summary>
    Task<IReadOnlyList<FormCatalogStoredItemRow>> ListItemsByCodesAsync(Guid catalogId, IReadOnlyCollection<string> normalizedCodes,
        CancellationToken ct);

    /// <summary>
    /// Para cada búsqueda, las opciones cuyo código o texto la contienen, sin mirar mayúsculas ni acentos (como
    /// <see cref="ListItemsAsync"/>), por posición y hasta <paramref name="perSearch"/>: lo que resuelve, en una sola consulta,
    /// las opciones que nombra el asistente (§17).
    /// </summary>
    Task<IReadOnlyList<FormCatalogItemCandidateRow>> ListItemCandidatesAsync(Guid catalogId, IReadOnlyCollection<string> searches,
        int perSearch, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Lecturas de las respuestas de un formulario de la organización activa (E15): el esquema del pedido y la planilla (B4), los conteos
/// de «Filtros» (B6), donde cada dimensión ignora solo su propio filtro, el detalle y la navegación (B7), el Excel (B8) y el tablero
/// con los ajustes de quien mira (B9).
/// </summary>
public interface IFormRecordReader
{
    /// <summary>
    /// Lo que arma el esquema de columnas, leído una vez por pedido: las versiones publicadas, los campos sellados de cada pregunta y los
    /// catálogos que usan; <c>null</c> si el formulario no existe en la organización activa.
    /// </summary>
    Task<FormRecordSchemaSourceRow?> FindSchemaSourceAsync(Guid formId, CancellationToken ct, Guid? ownRespondentUserId = null);

    /// <summary>Una página de la planilla con los filtros y el orden de <paramref name="query"/>, y los valores de sus filas.</summary>
    Task<FormRecordPageResponse> SearchAsync(FormRecordQuery query, PagedRequest page, CancellationToken ct);

    /// <summary>
    /// Una respuesta del formulario en las versiones fijas de <paramref name="query"/>, con los títulos de su versión y sus valores;
    /// <c>null</c> si no existe en la organización activa, es de otro formulario o de una versión fuera del pedido.
    /// </summary>
    Task<FormRecordDetailRow?> FindAsync(FormRecordQuery query, Guid recordId, CancellationToken ct);

    Task<PagedResult<FormRecordHistoryRow>?> ListHistoryAsync(Guid definitionId, Guid recordId, Guid? ownerId,
        FormRecordHistoryRequest request, CancellationToken ct);

    Task<FormLifecycleWorkflowRow> ReadLifecycleWorkflowAsync(Guid definitionId, CancellationToken ct);

    /// <summary>
    /// La anterior, la siguiente, la posición y el total de una respuesta con los filtros y el orden de <paramref name="query"/>, los
    /// de la planilla; <c>null</c> si los filtros la dejan afuera o no existe.
    /// </summary>
    Task<FormRecordNavigationResponse?> FindNavigationAsync(FormRecordQuery query, Guid recordId, CancellationToken ct);

    /// <summary>Si las respuestas de un formulario de la organización activa tienen archivos.</summary>
    Task<bool> HasFilesAsync(Guid formId, CancellationToken ct);

    /// <summary>Cuántas respuestas cumplen todos los filtros de <paramref name="query"/>.</summary>
    Task<int> CountAsync(FormRecordQuery query, CancellationToken ct);

    Task<int?> CountUnresolvedAsync(Guid formId, CancellationToken ct);

    /// <summary>
    /// Una página de las empresas, las personas o las opciones de una pregunta de catálogo que aparecen en alguna respuesta del
    /// formulario, cada una con cuántas respuestas la tienen ignorando el filtro de su dimensión: primero «Sin empresa», después las
    /// que más respuestas tienen y, con la misma cantidad, la más reciente.
    /// </summary>
    Task<PagedResult<FormRecordFacetOptionRow>> ListFacetOptionsAsync(FormRecordQuery query, FormRecordFacetOptionsQuery options,
        PagedRequest page, CancellationToken ct);

    /// <summary>
    /// Las empresas o las personas que aparecen en alguna respuesta de las versiones fijas del formulario, sin repetir y sin «Sin
    /// empresa»: entre ellas se busca por nombre, así una que cargó aparece aunque haya muchas con ese nombre en la organización.
    /// </summary>
    Task<IReadOnlyList<FormRecordFacetIdRow>> ListFacetIdsAsync(FormRecordQuery query, FormRecordFacetDimension dimension,
        CancellationToken ct);

    /// <summary>
    /// Cuántas respuestas tienen cada versión, opción propia o valor de sí o no de la dimensión, ignorando su propio filtro, en una
    /// consulta agrupada; «elegir varias» cuenta la respuesta en cada opción elegida.
    /// </summary>
    Task<IReadOnlyList<FormRecordFacetCountRow>> ListValueCountsAsync(FormRecordQuery query, FormRecordFacetDimension dimension,
        CancellationToken ct);

    /// <summary>Respondidas, no preguntadas y el total de una pregunta, ignorando sus propias condiciones, en una consulta.</summary>
    Task<FormRecordFieldCounts> CountFieldAsync(FormRecordQuery query, FormRecordFacetDimension dimension, CancellationToken ct);

    /// <summary>Cuántas respuestas caen en cada rango de «Recibida», ignorando su propio filtro, en una consulta.</summary>
    Task<FormRecordReceivedCounts> CountReceivedAsync(FormRecordQuery query, FormRecordReceivedRanges ranges, CancellationToken ct);

    /// <summary>
    /// Las respuestas que exporta el Excel, con los filtros y el orden de <paramref name="query"/>, hasta <paramref name="limit"/>, en
    /// una consulta: el id, quién la cargó y cuántos ítems tiene el bloque exportado, sin hidratar valores.
    /// </summary>
    Task<IReadOnlyList<FormRecordExportIdRow>> ListExportIdsAsync(FormRecordQuery query, int limit, IReadOnlyList<Guid> blockIds,
        CancellationToken ct);

    /// <summary>
    /// Esas respuestas, dentro de las versiones fijas de <paramref name="query"/>, con sus valores: un lote del Excel, sin volver a
    /// filtrar ni ordenar. Una que ya no está no viene.
    /// </summary>
    Task<FormRecordExportBatchResponse> ListExportBatchAsync(FormRecordQuery query, IReadOnlyList<Guid> recordIds, bool withItems,
        CancellationToken ct);

    /// <summary>
    /// Lo que el tablero lee con los filtros de <paramref name="query"/>, agrupado en SQL: el total con la primera y la última
    /// respuesta, cada pregunta de número, los períodos desde <see cref="FormDashboardQuery.BucketsFromUtc"/> en la zona de quien mira,
    /// las opciones elegidas de cada pregunta de elegir con cuántas la contestaron y sus sumas, y las primeras siete personas que más
    /// cargaron (una más que las filas del tablero, para saber si hay «Otras»).
    /// </summary>
    Task<FormDashboardSourceResponse> ListDashboardAsync(FormRecordQuery query, FormDashboardQuery dashboard, CancellationToken ct);

    /// <summary>
    /// Las sumas de los números en las filas que muestra el tablero (cada opción, cada persona y «Otras», con las respuestas que
    /// eligieron alguna opción que no se muestra, contadas una vez) y la última etiqueta sellada de cada opción que se muestra.
    /// </summary>
    Task<FormDashboardBreakdownResponse> ListDashboardBreakdownAsync(FormRecordQuery query, FormDashboardShownQuery shown,
        CancellationToken ct);

    /// <summary>Los ajustes del tablero que guardó esa cuenta para ese formulario, como JSON; <c>null</c> si nunca guardó.</summary>
    Task<string?> FindDashboardSettingsAsync(Guid userId, Guid formId, CancellationToken ct);
}

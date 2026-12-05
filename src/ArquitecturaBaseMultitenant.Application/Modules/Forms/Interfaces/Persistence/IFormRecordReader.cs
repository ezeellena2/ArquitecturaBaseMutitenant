using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>
/// Lecturas de las respuestas de un formulario de la organización activa (E15): el esquema del pedido y la planilla (B4), los conteos
/// de «Filtros» (B6), donde cada dimensión ignora solo su propio filtro, el detalle y la navegación (B7), y el Excel (B8).
/// </summary>
public interface IFormRecordReader
{
    /// <summary>
    /// Lo que arma el esquema de columnas, leído una vez por pedido: las versiones publicadas, los campos sellados de cada pregunta y los
    /// catálogos que usan; <c>null</c> si el formulario no existe en la organización activa.
    /// </summary>
    Task<FormRecordSchemaSourceRow?> FindSchemaSourceAsync(Guid formId, CancellationToken ct);

    /// <summary>Una página de la planilla con los filtros y el orden de <paramref name="query"/>, y los valores de sus filas.</summary>
    Task<FormRecordPageResponse> SearchAsync(FormRecordQuery query, PagedRequest page, CancellationToken ct);

    /// <summary>
    /// Una respuesta del formulario en las versiones fijas de <paramref name="query"/>, con los títulos de su versión y sus valores;
    /// <c>null</c> si no existe en la organización activa, es de otro formulario o de una versión fuera del pedido.
    /// </summary>
    Task<FormRecordDetailRow?> FindAsync(FormRecordQuery query, Guid recordId, CancellationToken ct);

    /// <summary>
    /// La anterior, la siguiente, la posición y el total de una respuesta con los filtros y el orden de <paramref name="query"/>, los
    /// de la planilla; <c>null</c> si los filtros la dejan afuera o no existe.
    /// </summary>
    Task<FormRecordNavigationResponse?> FindNavigationAsync(FormRecordQuery query, Guid recordId, CancellationToken ct);

    /// <summary>Cuántas respuestas cumplen todos los filtros de <paramref name="query"/>.</summary>
    Task<int> CountAsync(FormRecordQuery query, CancellationToken ct);

    /// <summary>
    /// Una página de las empresas, las personas o las opciones de una pregunta de catálogo que aparecen en alguna respuesta del
    /// formulario, cada una con cuántas respuestas la tienen ignorando el filtro de su dimensión: primero «Sin empresa», después las
    /// que más respuestas tienen y, con la misma cantidad, la más reciente.
    /// </summary>
    Task<PagedResult<FormRecordFacetOptionRow>> ListFacetOptionsAsync(FormRecordQuery query, FormRecordFacetOptionsQuery options,
        PagedRequest page, CancellationToken ct);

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
    /// una consulta: solo el id y quién la cargó, sin valores.
    /// </summary>
    Task<IReadOnlyList<FormRecordExportIdRow>> ListExportIdsAsync(FormRecordQuery query, int limit, CancellationToken ct);

    /// <summary>
    /// Esas respuestas, dentro de las versiones fijas de <paramref name="query"/>, con sus valores: un lote del Excel, sin volver a
    /// filtrar ni ordenar. Una que ya no está no viene.
    /// </summary>
    Task<FormRecordExportBatchResponse> ListExportBatchAsync(FormRecordQuery query, IReadOnlyList<Guid> recordIds, CancellationToken ct);
}

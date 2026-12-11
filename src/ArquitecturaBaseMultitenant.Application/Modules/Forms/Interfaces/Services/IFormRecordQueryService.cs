using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Lectura de las respuestas de un formulario (E15): las columnas, la planilla con sus filtros y su orden, los conteos de «Filtros»
/// con las páginas de opciones de cada dimensión (B6), y el detalle de una respuesta y su lugar en la planilla (B7).
/// </summary>
public interface IFormRecordQueryService
{
    Task<Result<FormRecordColumnsResponse>> GetColumnsAsync(Guid formId, CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization);

    Task<Result<PagedResult<FormRecordRowResponse>>> SearchAsync(Guid formId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization);

    Task<Result<FormRecordFacetsResponse>> GetFacetsAsync(Guid formId, FormRecordFacetsRequest request,
        CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization);

    Task<Result<PagedResult<FormRecordFacetOptionResponse>>> ListFacetOptionsAsync(Guid formId, FormRecordFacetOptionsRequest request,
        CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization);

    /// <summary>Una respuesta en la forma de la versión con que se cargó, con su origen si llegó desde una conversación (266 y 267).</summary>
    Task<Result<FormRecordDetailResponse>> GetRecordAsync(Guid formId, Guid recordId, CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization);

    /// <summary>
    /// La anterior, la siguiente, la posición y el total de una respuesta con los filtros y el orden de la planilla (precisión 4); la
    /// página de <paramref name="request"/> no cuenta.
    /// </summary>
    Task<Result<FormRecordNavigationResponse>> GetNavigationAsync(Guid formId, Guid recordId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken, FormRecordReadScope scope = FormRecordReadScope.Organization);
}

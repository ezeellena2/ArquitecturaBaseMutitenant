using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Lectura de las respuestas de un formulario (E15): las columnas, la planilla con sus filtros y su orden, y los conteos de «Filtros»
/// con las páginas de opciones de cada dimensión (B6).
/// </summary>
public interface IFormRecordQueryService
{
    Task<Result<FormRecordColumnsResponse>> GetColumnsAsync(Guid formId, CancellationToken cancellationToken);

    Task<Result<PagedResult<FormRecordRowResponse>>> SearchAsync(Guid formId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken);

    Task<Result<FormRecordFacetsResponse>> GetFacetsAsync(Guid formId, FormRecordFacetsRequest request,
        CancellationToken cancellationToken);

    Task<Result<PagedResult<FormRecordFacetOptionResponse>>> ListFacetOptionsAsync(Guid formId, FormRecordFacetOptionsRequest request,
        CancellationToken cancellationToken);
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Lectura de las respuestas de un formulario (E15): las columnas y la planilla con sus filtros y su orden.</summary>
public interface IFormRecordQueryService
{
    Task<Result<FormRecordColumnsResponse>> GetColumnsAsync(Guid formId, CancellationToken cancellationToken);

    Task<Result<PagedResult<FormRecordRowResponse>>> SearchAsync(Guid formId, SearchFormRecordsRequest request,
        CancellationToken cancellationToken);
}

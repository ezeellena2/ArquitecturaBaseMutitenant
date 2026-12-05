using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>El Excel de las respuestas de un formulario, con los filtros y el orden de la planilla (E15, B8).</summary>
public interface IFormRecordExportService
{
    /// <summary>
    /// Hasta 10.000 respuestas en un .xlsx, una exportación a la vez por persona; con más, <c>Forms.RecordExport.TooMany</c>.
    /// </summary>
    Task<Result<FormRecordFileResponse>> ExportAsync(Guid formId, ExportFormRecordsRequest request, CancellationToken cancellationToken);
}

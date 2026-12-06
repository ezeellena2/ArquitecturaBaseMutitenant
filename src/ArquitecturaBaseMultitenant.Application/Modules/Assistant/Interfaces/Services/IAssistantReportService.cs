using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

/// <summary>
/// Los reportes de los mensajes (ADR 0074, pilar 2), solo de quien pide: leer la tarjeta y descargar la planilla. Los dos vuelven
/// a ejecutar la consulta guardada con los permisos de ese momento; uno de otra persona u organización es
/// <c>Assistant.Report.NotFound</c>.
/// </summary>
public interface IAssistantReportService
{
    /// <summary>La tarjeta: las primeras <see cref="AssistantTechnicalLimits.QuickRows"/> filas y el total, o por qué ya no está disponible.</summary>
    Task<Result<AssistantReportResponse>> GetAsync(Guid reportId, CancellationToken ct);

    /// <summary>La planilla con todas las filas hasta el tope de la descarga; pasarlo es <c>Assistant.Report.TooManyRows</c>.</summary>
    Task<Result<AssistantFileResponse>> ExportAsync(Guid reportId, AssistantReportExportFormat? format, CancellationToken ct);
}

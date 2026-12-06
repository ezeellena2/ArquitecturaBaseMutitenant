using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Los reportes de los mensajes (ADR 0074, pilar 2). Publicado en el contrato de la etapa del catálogo (KAN-335): responde 501
/// <c>General.Contract.NotImplemented</c> hasta que B5 lo conecte con el reporte guardado y el motor.
/// </summary>
internal sealed class AssistantReportService(TimeProvider clock, ILogger<AssistantReportService> logger) : IAssistantReportService
{
    public Task<Result<AssistantReportResponse>> GetAsync(Guid reportId, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantReportResponse>(logger, clock, "AssistantReportGet",
            () => Task.FromResult<Result<AssistantReportResponse>>(ContractErrors.NotImplemented));

    public Task<Result<AssistantFileResponse>> ExportAsync(Guid reportId, AssistantReportExportFormat? format, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantFileResponse>(logger, clock, "AssistantReportExport",
            () => Task.FromResult<Result<AssistantFileResponse>>(ContractErrors.NotImplemented));
}

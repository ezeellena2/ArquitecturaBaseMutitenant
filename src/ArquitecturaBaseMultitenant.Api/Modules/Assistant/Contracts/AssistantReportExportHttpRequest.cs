using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;

/// <summary>La descarga de un reporte: <c>xlsx</c> o <c>csv</c>, con todas sus filas hasta el tope.</summary>
public sealed record AssistantReportExportHttpRequest(AssistantReportExportFormat? Format);

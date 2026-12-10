using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// El reporte de un mensaje (ADR 0074, pilar 2), leído por id desde su tarjeta. El reporte guardado es solo la consulta: las filas
/// y los nombres se calculan en cada lectura, con los permisos de ese momento, y van como mucho las primeras
/// <see cref="AssistantTechnicalLimits.QuickRows"/>. Con <c>Unavailable</c>, no hay columnas ni filas, y sin dataset tampoco título.
/// </summary>
public sealed record AssistantReportResponse(Guid Id, string Dataset, int Version, string? Title, IReadOnlyList<AssistantReportColumnResponse> Columns,
    IReadOnlyList<IReadOnlyList<JsonElement>> Rows, int TotalRows, AssistantReportUnavailableReason? Unavailable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? CanExport = null);

/// <summary>Una columna de la tarjeta: su clave, su tipo y su nombre en la cultura de quien pide.</summary>
public sealed record AssistantReportColumnResponse(string Key, ReportColumnType Type, string Label);

/// <summary>
/// Lo que el mensaje del historial y del SSE dice de su reporte, con su nombre para que la tarjeta lo muestre mientras carga o si
/// falla la lectura (sin el dataset, <c>null</c>); lo demás lo calcula el GET del reporte.
/// </summary>
public sealed record AssistantMessageReportResponse(Guid Id, string Dataset, int Version, string? Title);

/// <summary>Por qué un reporte ya no está disponible: el dataset ya no está, el módulo está apagado, sin el permiso o una persona dada de baja.</summary>
public enum AssistantReportUnavailableReason
{
    [JsonStringEnumMemberName("dataset")] Dataset,
    [JsonStringEnumMemberName("module")] Module,
    [JsonStringEnumMemberName("permission")] Permission,
    [JsonStringEnumMemberName("subject")] Subject,
}

/// <summary>El formato de la descarga de un reporte.</summary>
public enum AssistantReportExportFormat
{
    [JsonStringEnumMemberName("xlsx")] Xlsx,
    [JsonStringEnumMemberName("csv")] Csv,
}

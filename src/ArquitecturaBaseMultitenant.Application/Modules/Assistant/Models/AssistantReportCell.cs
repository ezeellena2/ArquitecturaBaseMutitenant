namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Una celda del <c>.xlsx</c> de un reporte: un texto, un número, un día civil, una fecha y hora ya en la zona de la organización o un
/// sí/no; todo null es una celda vacía.
/// </summary>
public sealed record AssistantReportCell(string? Text, decimal? Number = null, DateOnly? Date = null, DateTime? LocalTimestamp = null,
    bool? Boolean = null);

using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

/// <summary>
/// La planilla de la descarga de un reporte (ADR 0074, pilar 2), sobre la planilla tabular común de Infrastructure: un
/// <c>.xlsx</c> con celdas tipadas o un <c>.csv</c> con <c>;</c> y BOM, los dos protegidos contra fórmulas.
/// </summary>
public interface IAssistantReportSpreadsheet
{
    Task<byte[]> WriteXlsxAsync(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<AssistantReportCell>> rows,
        CancellationToken ct);

    /// <summary>Un CSV de textos ya formateados en la cultura de quien descarga.</summary>
    byte[] WriteCsv(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows);
}

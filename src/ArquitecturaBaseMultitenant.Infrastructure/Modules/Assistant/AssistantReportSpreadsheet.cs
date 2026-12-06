using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// La planilla de la descarga de un reporte (ADR 0074, pilar 2): delega ClosedXML, el CSV y la protección contra fórmulas en
/// <see cref="TabularSpreadsheet"/>, y solo traduce las celdas del reporte. El ancho se mide con las primeras filas.
/// </summary>
internal sealed class AssistantReportSpreadsheet : IAssistantReportSpreadsheet
{
    private const int SizedRows = 200;

    public Task<byte[]> WriteXlsxAsync(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<AssistantReportCell>> rows,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        return TabularSpreadsheet.WriteWorkbookAsync(sheetName, [.. headers.Select(header => new TabularHeader(header))],
            rows.Select(row => (IReadOnlyList<TabularCell>)[.. row.Select(cell => new TabularCell(cell.Text, cell.Number, cell.Date,
                Timestamp: cell.LocalTimestamp, Boolean: cell.Boolean))]).ToAsyncEnumerable(), SizedRows, ct);
    }

    public byte[] WriteCsv(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows) => TabularSpreadsheet.WriteCsv(headers, rows);
}

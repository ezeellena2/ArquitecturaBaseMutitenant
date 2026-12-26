using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// El Excel de las respuestas (E15, B8, KAN-839): delega la escritura por partes en archivo temporal y la protección contra
/// fórmulas en <see cref="TabularSpreadsheet"/>, y solo traduce las celdas de Forms. El ancho de las columnas se mide con las
/// primeras filas, para no recorrer diez mil.
/// </summary>
internal sealed class FormRecordSpreadsheet : IFormRecordSpreadsheet
{
    private const int SizedRows = 200;

    public Task<Stream> WriteAsync(FormRecordSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rows);
        TabularHeader[] headers = [.. layout.Headers.Select(header => new TabularHeader(header))];
        return TabularSpreadsheet.WriteWorkbookStreamAsync(layout.Name, headers, ToTabularAsync(rows, ct), SizedRows, ct);
    }

    private static async IAsyncEnumerable<IReadOnlyList<TabularCell>> ToTabularAsync(
        IAsyncEnumerable<IReadOnlyList<FormRecordCell>> rows,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var row in rows.WithCancellation(ct))
        {
            var cells = new TabularCell[row.Count];
            for (var index = 0; index < row.Count; index++)
            {
                var cell = row[index];
                cells[index] = new TabularCell(cell.Text, cell.Number, cell.Date, cell.Format, cell.Timestamp, cell.Boolean);
            }
            yield return cells;
        }
    }
}

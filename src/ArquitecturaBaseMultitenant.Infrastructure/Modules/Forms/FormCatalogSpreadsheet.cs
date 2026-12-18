using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>
/// La planilla de las opciones de un catálogo: delega la lectura acotada, el escaneo <c>.xlsx</c>, ClosedXML y el parser
/// <c>.csv</c> en <see cref="TabularSpreadsheet"/>, y solo traduce sus filas y celdas al contrato de Forms.
/// </summary>
internal sealed class FormCatalogSpreadsheet : IFormCatalogSpreadsheet
{
    private const int SizedRows = 200;

    public Task<byte[]> WriteAsync(FormCatalogSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormCatalogCell>> rows,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(rows);
        TabularHeader[] headers = [.. layout.Headers.Select(header => new TabularHeader(header.Text, header.Note))];
        return TabularSpreadsheet.WriteWorkbookAsync(layout.Name, headers, MapRowsAsync(rows, ct), SizedRows, ct);
    }

    public async Task<FormCatalogSheetRead> ReadAsync(string? fileName, Stream content, FormCatalogFileLimits limits,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        var options = new TabularReadOptions(
            new TabularReadLimits(FormCatalogLimits.MaxFileBytes, limits.MaxColumns, limits.MaxRows, limits.MaxCells,
                limits.MaxUncompressedBytes, limits.MaxEntries),
            PreserveTypedCells: true,
            SkipBlankRows: true,
            FailWhenRowsExceedMax: true,
            RequireHeaderRow: false,
            ComputeSha256: true)
        { IncludeFirstRowAsData = limits.IncludeFirstRowAsData, IdentifyTotals = limits.IdentifyTotals };

        var read = await TabularSpreadsheet.ReadAsync(fileName, content, options, ct);
        return read.Status switch
        {
            TabularReadStatus.Read => new FormCatalogSheetRead(
                FormCatalogSheetStatus.Read,
                read.SheetName,
                read.Headers,
                [.. read.Rows.Select(row => new FormCatalogSheetRow(row.Number,
                    [.. row.Cells.Select(cell => new FormCatalogCell(cell.Text, cell.Number, cell.Date, cell.Format)
                    {
                        IsTableTotal = cell.IsTableTotal,
                        IsAmbiguousAggregate = cell.IsAmbiguousAggregate,
                    })])
                {
                    IsTotalsRow = row.IsTotalsRow,
                })],
                read.Sha256),
            TabularReadStatus.OverLimits => FormCatalogSheetRead.OverLimits,
            _ => FormCatalogSheetRead.Invalid,
        };
    }

    private static async IAsyncEnumerable<IReadOnlyList<TabularCell>> MapRowsAsync(
        IAsyncEnumerable<IReadOnlyList<FormCatalogCell>> rows,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var row in rows.WithCancellation(ct))
            yield return [.. row.Select(cell => new TabularCell(cell.Text, cell.Number, cell.Date, cell.Format))];
    }
}

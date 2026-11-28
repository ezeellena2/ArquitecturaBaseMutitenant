using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// La planilla de contactos: delega la lectura acotada, el escaneo <c>.xlsx</c>, ClosedXML y el parser <c>.csv</c> en
/// <see cref="TabularSpreadsheet"/>, y solo adapta el resultado al contrato de WhatsApp.
/// </summary>
internal sealed class WhatsAppContactSpreadsheet : IWhatsAppContactSpreadsheet
{
    internal const int MaxFileBytes = SpreadsheetScanner.DefaultMaxFileBytes;
    private const int MaxColumns = 64;
    internal static readonly SpreadsheetScanLimits ScanLimits = new(
        MaxUncompressedBytes: 100L * 1024 * 1024,
        MaxCells: 640_128,
        MaxEntries: 1_000);

    public byte[] WriteSample(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<string> example) =>
        TabularSpreadsheet.WriteTextWorkbook(sheetName, headers, [example]);

    public async Task<WhatsAppSpreadsheet?> ReadAsync(string? fileName, Stream content, int maxRows, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        var options = new TabularReadOptions(
            new TabularReadLimits(MaxFileBytes, MaxColumns, maxRows, ScanLimits.MaxCells, ScanLimits.MaxUncompressedBytes,
                ScanLimits.MaxEntries, ScanLimits.MaxSheets),
            PreserveTypedCells: false,
            SkipBlankRows: false,
            FailWhenRowsExceedMax: false,
            RequireHeaderRow: true);

        var read = await TabularSpreadsheet.ReadAsync(fileName, content, options, ct);
        if (read.Status != TabularReadStatus.Read) return null;
        return new WhatsAppSpreadsheet(
            read.Headers,
            [.. read.Rows.Select(row => new WhatsAppSpreadsheetRow(row.Number, [.. row.Cells.Select(cell => cell.Text)]))]);
    }
}

using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;
using ClosedXML.Excel;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Spreadsheets;

/// <summary>
/// El lector y escritor tabular común en <see cref="TabularSpreadsheet"/>: modos tipado vs texto, omisión o conservación
/// de filas vacías, corte o falla por tope de filas, cálculo opcional de SHA-256, CSV estricto y protección contra fórmulas.
/// </summary>
public sealed class TabularSpreadsheetTests
{
    private static readonly TabularReadLimits BaseLimits = new(
        MaxFileBytes: 1024 * 1024,
        MaxColumns: 10,
        MaxRows: 2,
        MaxCells: 1_000,
        MaxUncompressedBytes: 5L * 1024 * 1024,
        MaxEntries: 100);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Write_and_read_roundtrips_typed_cells_comments_and_sha256()
    {
        TabularHeader[] headers = [new("Código", "Obligatorio"), new("Cantidad"), new("Fecha"), new("Texto")];
        IReadOnlyList<TabularCell>[] rows =
        [
            [new("A"), new(null, Number: 12.5m), new(null, Date: new DateOnly(2026, 5, 10)), new("=1+1")],
        ];

        var bytes = await TabularSpreadsheet.WriteWorkbookAsync("Datos", headers, ToAsync(rows), sizedRows: 50, Ct);

        using (var workbook = new XLWorkbook(new MemoryStream(bytes, writable: false)))
        {
            var sheet = workbook.Worksheets.First();
            Assert.Equal("Obligatorio", sheet.Cell(1, 1).GetComment().Text);
            Assert.True(sheet.Cell(2, 4).Style.IncludeQuotePrefix);
        }

        var options = new TabularReadOptions(BaseLimits, PreserveTypedCells: true, SkipBlankRows: true,
            FailWhenRowsExceedMax: true, RequireHeaderRow: false, ComputeSha256: true);
        using var stream = new MemoryStream(bytes, writable: false);
        var read = await TabularSpreadsheet.ReadAsync("datos.xlsx", stream, options, Ct);

        Assert.Equal(TabularReadStatus.Read, read.Status);
        Assert.Equal("Datos", read.SheetName);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), read.Sha256);
        Assert.Equal(["Código", "Cantidad", "Fecha", "Texto"], read.Headers);
        var row = Assert.Single(read.Rows);
        Assert.Equal(2, row.Number);
        Assert.Equal("A", row.Cells[0].Text);
        Assert.Equal(12.5m, row.Cells[1].Number);
        Assert.Equal(new DateOnly(2026, 5, 10), row.Cells[2].Date);
        Assert.Equal("=1+1", row.Cells[3].Text);
    }

    [Fact]
    public async Task Row_cap_either_fails_over_limits_or_stops_at_max_plus_one_depending_on_options()
    {
        var csv = Encoding.UTF8.GetBytes("A,B\n1,x\n2,y\n3,z\n4,w\n");

        var failOptions = new TabularReadOptions(BaseLimits with { MaxRows = 2 }, PreserveTypedCells: false,
            SkipBlankRows: true, FailWhenRowsExceedMax: true, RequireHeaderRow: false);
        using (var stream = new MemoryStream(csv, writable: false))
        {
            var failed = await TabularSpreadsheet.ReadAsync("datos.csv", stream, failOptions, Ct);
            Assert.Equal(TabularReadStatus.OverLimits, failed.Status);
        }

        var stopOptions = failOptions with { FailWhenRowsExceedMax = false, RequireHeaderRow = true };
        using (var stream = new MemoryStream(csv, writable: false))
        {
            var stopped = await TabularSpreadsheet.ReadAsync("datos.csv", stream, stopOptions, Ct);
            Assert.Equal(TabularReadStatus.Read, stopped.Status);
            Assert.Equal(3, stopped.Rows.Count);
        }
    }

    [Fact]
    public async Task RequireHeaderRow_rejects_empty_csv_and_blank_header_while_allowing_empty_when_optional()
    {
        var empty = Array.Empty<byte>();
        var required = new TabularReadOptions(BaseLimits, PreserveTypedCells: false, SkipBlankRows: false,
            FailWhenRowsExceedMax: false, RequireHeaderRow: true);
        var optional = required with { RequireHeaderRow = false };

        using (var stream = new MemoryStream(empty, writable: false))
            Assert.Equal(TabularReadStatus.Invalid, (await TabularSpreadsheet.ReadAsync("vacio.csv", stream, required, Ct)).Status);

        using (var stream = new MemoryStream(empty, writable: false))
        {
            var read = await TabularSpreadsheet.ReadAsync("vacio.csv", stream, optional, Ct);
            Assert.Equal(TabularReadStatus.Read, read.Status);
            Assert.Empty(read.Headers);
            Assert.Empty(read.Rows);
        }

        var blankHeader = Encoding.UTF8.GetBytes("  ;  \n1;2\n");
        using (var stream = new MemoryStream(blankHeader, writable: false))
            Assert.Equal(TabularReadStatus.Invalid, (await TabularSpreadsheet.ReadAsync("blanco.csv", stream, required, Ct)).Status);
    }

    [Fact]
    public async Task WriteTextWorkbook_protects_formula_characters_and_reads_back_unchanged()
    {
        var bytes = TabularSpreadsheet.WriteTextWorkbook("Contactos", ["Nombre", "=Etiqueta"], [["+Ana", "@VIP"]]);

        using (var workbook = new XLWorkbook(new MemoryStream(bytes, writable: false)))
        {
            var sheet = workbook.Worksheets.First();
            Assert.True(sheet.Cell(1, 2).Style.IncludeQuotePrefix);
            Assert.True(sheet.Cell(2, 1).Style.IncludeQuotePrefix);
            Assert.True(sheet.Cell(2, 2).Style.IncludeQuotePrefix);
        }

        var options = new TabularReadOptions(BaseLimits, PreserveTypedCells: false, SkipBlankRows: false,
            FailWhenRowsExceedMax: false, RequireHeaderRow: true);
        using var stream = new MemoryStream(bytes, writable: false);
        var read = await TabularSpreadsheet.ReadAsync("contactos.xlsx", stream, options, Ct);

        Assert.Equal(TabularReadStatus.Read, read.Status);
        Assert.Equal(["Nombre", "=Etiqueta"], read.Headers);
        Assert.Equal(["+Ana", "@VIP"], Assert.Single(read.Rows).Cells.Select(cell => cell.Text));
    }

    private static async IAsyncEnumerable<IReadOnlyList<TabularCell>> ToAsync(IEnumerable<IReadOnlyList<TabularCell>> rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows) yield return row;
    }
}

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Spreadsheets;

/// <summary>
/// El lector y escritor tabular común en <see cref="TabularSpreadsheet"/>: modos tipado vs texto, omisión o conservación
/// de filas vacías, corte o falla por tope de filas, cálculo opcional de SHA-256, CSV estricto y protección contra fórmulas.
/// </summary>
[Collection(IsolatedMemoryTestGroup.Name)]
public sealed class TabularSpreadsheetTests
{
    private static readonly TabularReadLimits BaseLimits = new(
        MaxFileBytes: 1024 * 1024,
        MaxColumns: 10,
        MaxRows: 2,
        MaxCells: 1_000,
        MaxUncompressedBytes: 5L * 1024 * 1024,
        MaxEntries: 100);

    // Escribir por partes deja vivos cerca de 1 MB con 10.000 × 20 y con 100.000 × 5. Con las mismas 10.000 filas, el libro entero de
    // ClosedXML deja 16 MB; el paquete abierto también para lectura, 13, y juntar las filas antes de escribir, 24. Un tope mayor no
    // notaría si se vuelve a cualquiera de los tres.
    private const double MaxLiveMegabytes = 5;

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

    [Fact]
    public async Task WriteWorkbookStreamAsync_matches_ClosedXml_workbook_cell_by_cell_and_passes_OpenXmlValidator()
    {
        // 30 columnas (pasa de Z a AA..AD) y 230 filas (pasa las 200 de muestra y agrega un formato nuevo en la 225).
        TabularHeader[] headers =
        [
            new("N°"),
            new("=EncabezadoFormula"),
            new("+Mas"),
            new("-Menos"),
            new("@Arroba"),
            new("Texto"),
            new("Entero"),
            new("Decimal"),
            new("Monto (ARS)"),
            new("Latitud"),
            new("General"),
            new("Fecha"),
            new("Fecha ISO"),
            new("Recibida es-AR"),
            new("Recibida en-US"),
            new("Marca por defecto"),
            new("Sí/No"),
            new("Vacía"),
            .. Enumerable.Range(19, 12).Select(index => new TabularHeader($"Columna {index}")),
        ];

        var rows = new List<IReadOnlyList<TabularCell>>(230);
        for (var index = 1; index <= 230; index++)
        {
            if (index == 5)
            {
                // Fila completamente vacía en el medio: conserva la numeración de la siguiente sin inflar filas usadas.
                rows.Add([.. Enumerable.Repeat(TabularCell.Blank, headers.Length)]);
                continue;
            }

            var text = index switch
            {
                1 => "=SUMA(A1)",
                2 => "+1+1",
                3 => "-5",
                4 => "@usuario",
                6 => "\tcon tabulación",
                7 => "\rcon retorno",
                8 => "  espacios a los lados  ",
                9 => "línea 1\nlínea 2",
                10 => "línea 1\r\nlínea 2",
                11 => "<tag>&\"comillas\" 'simples'",
                12 => "_x000D_ literal",
                13 => "control\u0001aquí",
                14 => "emoji 🎉 y ñáéíóú",
                15 => string.Empty,
                16 => "1234567890123456",
                17 => "varias líneas" + Environment.NewLine + "según el sistema",
                _ => $"Texto fila {index}",
            };

            var date = index switch
            {
                1 => new DateOnly(1900, 2, 28),
                2 => new DateOnly(1900, 3, 1),
                _ => new DateOnly(2026, 11, 30).AddDays(index % 40),
            };

            var row = new TabularCell[headers.Length];
            row[0] = new($"VIS-{index:D6}");
            row[1] = new(text);
            row[2] = new(index % 4 == 0 ? null : $"Valor {index}");
            row[3] = new(index % 3 == 0 ? "—" : "No se mostró");
            row[4] = new("Frío; Ruido");
            row[5] = new(text);
            row[6] = new(null, Number: index == 1 ? 0m : index == 2 ? -0.00m : index * 100m, Format: "#,##0");
            row[7] = new(null, Number: index * 1.25m, Format: "#,##0.00");
            row[8] = new(null, Number: index * 12.25m, Format: "#,##0.00");
            row[9] = new(null, Number: -34.603722m, Format: "#,##0.000000");
            row[10] = new(null, Number: index == 225 ? 7.1234m : index + 0.5m, Format: index == 225 ? "#,##0.0000" : null);
            row[11] = new(null, Date: date, Format: "dd/mm/yyyy");
            row[12] = new(null, Date: date);
            row[13] = new(null, Timestamp: new DateTime(2026, 12, 1, 9, 5, 0).AddMinutes(index), Format: "dd/mm/yyyy\\, hh:mm");
            row[14] = new(null, Timestamp: new DateTime(2026, 12, 1, 14, 30, 0).AddMinutes(index), Format: "mm/dd/yyyy\\, hh:mm AM/PM");
            row[15] = new(null, Timestamp: new DateTime(2026, 12, 1, 12, 0, 0).AddMinutes(index));
            row[16] = index % 5 == 0 ? TabularCell.Blank : new(null, Boolean: index % 2 == 0);
            row[17] = TabularCell.Blank;
            for (var col = 18; col < headers.Length; col++)
                row[col] = col == headers.Length - 1 ? new(null, Number: index + col, Format: "#,##0") : new($"Extra {index}-{col}");
            rows.Add(row);
        }

        var expectedBytes = await TabularSpreadsheet.WriteWorkbookAsync("Respuestas", headers, ToAsync(rows), sizedRows: 200, Ct);
        await using var streamed = await TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", headers, ToAsync(rows), sizedRows: 200, Ct);

        Assert.True(streamed.CanSeek);
        Assert.Equal(0, streamed.Position);
        AssertValidOpenXml(streamed);
        streamed.Position = 0;

        using (var expectedBook = new XLWorkbook(new MemoryStream(expectedBytes, writable: false)))
        using (var actualBook = new XLWorkbook(streamed))
        {
            AssertWorkbooksEqualCellByCell(expectedBook, actualBook);
        }

        // También sin filas de datos (solo encabezados) y pasando el escáner de seguridad y el lector común.
        var expectedEmpty = await TabularSpreadsheet.WriteWorkbookAsync("Vacía", headers[..5], ToAsync([]), sizedRows: 200, Ct);
        await using var actualEmpty = await TabularSpreadsheet.WriteWorkbookStreamAsync("Vacía", headers[..5], ToAsync([]), sizedRows: 200, Ct);
        AssertValidOpenXml(actualEmpty);
        actualEmpty.Position = 0;
        using (var expectedBook = new XLWorkbook(new MemoryStream(expectedEmpty, writable: false)))
        using (var actualBook = new XLWorkbook(actualEmpty))
        {
            AssertWorkbooksEqualCellByCell(expectedBook, actualBook);
        }

        streamed.Position = 0;
        var readOptions = new TabularReadOptions(
            new TabularReadLimits(10 * 1024 * 1024, 50, 500, 20_000, 50L * 1024 * 1024, 100),
            PreserveTypedCells: true, SkipBlankRows: true, FailWhenRowsExceedMax: true, RequireHeaderRow: true);
        var readBack = await TabularSpreadsheet.ReadAsync("respuestas.xlsx", streamed, readOptions, Ct);
        Assert.Equal(TabularReadStatus.Read, readBack.Status);
        Assert.Equal("Respuestas", readBack.SheetName);
        Assert.Equal(headers.Select(header => header.Text), readBack.Headers);
        Assert.Equal(229, readBack.Rows.Count);
        Assert.Equal("=SUMA(A1)", readBack.Rows[0].Cells[1].Text);
        Assert.Equal(12.25m, readBack.Rows[0].Cells[8].Number);
    }

    /// <summary>
    /// Los dos textos en que el libro por partes no sale igual que el de ClosedXML, que les cambia algo: le saca el apóstrofo al que
    /// empieza con uno y lee distinto el que ya trae escritas las marcas de un carácter especial.
    /// </summary>
    [Theory]
    [InlineData("'Los Pinos'")]
    [InlineData("'=1+1")]
    [InlineData("_x005F_x000D_")]
    public async Task WriteWorkbookStreamAsync_keeps_texts_that_ClosedXml_would_change(string text)
    {
        await using var stream = await TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", [new(text)], ToAsync([[new(text)]]), 200, Ct);
        AssertValidOpenXml(stream);
        stream.Position = 0;
        using var workbook = new XLWorkbook(stream);
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal(text, sheet.Cell(1, 1).GetString());
        Assert.Equal(text, sheet.Cell(2, 1).GetString());
        Assert.False(sheet.Cell(2, 1).HasFormula);
    }

    [Fact]
    public async Task WriteWorkbookStreamAsync_rejects_a_header_note_and_a_text_that_does_not_fit_in_a_cell()
    {
        var note = await Assert.ThrowsAsync<ArgumentException>(() =>
            TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", [new("N°", "Obligatorio")], ToAsync([]), 200, Ct));
        Assert.Equal("headers", note.ParamName);

        // Excel admite 32.767 caracteres por celda. Pasa después de las filas que se miden, donde ya no interviene ClosedXML.
        static IReadOnlyList<TabularCell>[] Rows(int length) =>
            [.. Enumerable.Range(1, 210).Select(index => (TabularCell[])[new(index == 210 ? new string('x', length) : "corto")])];
        await using (var fits = await TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", [new("N°")], ToAsync(Rows(32_767)), 200, Ct))
        {
            using var workbook = new XLWorkbook(fits);
            Assert.Equal(32_767, workbook.Worksheets.First().Cell(211, 1).GetString().Length);
        }

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            TabularSpreadsheet.WriteWorkbookAsync("Respuestas", [new("N°")], ToAsync(Rows(32_768)), 200, Ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", [new("N°")], ToAsync(Rows(32_768)), 200, Ct));
    }

    [Fact]
    public async Task WriteWorkbookStreamAsync_streams_ten_thousand_rows_with_twenty_columns_under_five_megabytes()
    {
        const int rowCount = 10_000;
        const int columnCount = 20;
        TabularHeader[] headers =
        [
            new("N°"), new("Recibida"), new("Cargó"), new("Canal"), new("Estado"), new("Empresas"),
            .. Enumerable.Range(1, columnCount - 6).Select(index => new TabularHeader($"Pregunta {index}")),
        ];

        var peak = LiveMemoryPeak.Start();

        async IAsyncEnumerable<IReadOnlyList<TabularCell>> StreamRowsAsync()
        {
            var start = new DateTime(2026, 12, 1, 9, 0, 0);
            var date = new DateOnly(2026, 11, 30);
            for (var index = 1; index <= rowCount; index++)
            {
                if (index % 1_000 == 0) peak.Sample();

                yield return
                [
                    new($"VIS-{index:D6}"),
                    new(null, Timestamp: start.AddMinutes(index), Format: "dd/mm/yyyy\\, hh:mm"),
                    new($"Persona {index % 200:D3}"),
                    new("WhatsApp"),
                    new("Recibida"),
                    new("Empresa Norte"),
                    new(index % 10 == 0 ? $"=SUMA(A{index})" : $"Texto largo de ejemplo para la respuesta número {index}"),
                    new(null, Number: index * 1.25m, Format: "#,##0.00"),
                    new(null, Date: date.AddDays(index % 90), Format: "dd/mm/yyyy"),
                    new(null, Boolean: index % 2 == 0),
                    new(null, Number: index * 10m, Format: "#,##0"),
                    new("Frío; Ruido"),
                    new($"Código-{index:D6}"),
                    new(null, Number: -34.603722m, Format: "#,##0.000000"),
                    new(null, Number: -58.381592m, Format: "#,##0.000000"),
                    new(index % 5 == 0 ? null : $"Observación detallada fila {index}"),
                    new(null, Number: (index % 100) + 0.5m, Format: "#,##0.00"),
                    new(index % 3 == 0 ? "—" : "No se mostró"),
                    new($"Cliente {index % 50:D2}"),
                    new(null, Number: index * 12.25m, Format: "#,##0.00"),
                ];
            }

            await Task.CompletedTask;
        }

        await using var stream = await TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", headers, StreamRowsAsync(), 200, Ct);
        peak.Sample();
        peak.AssertUnder(MaxLiveMegabytes, $"10.000 × 20 en {stream.Length} bytes");

        Assert.Equal(0, stream.Position);
        Assert.Equal(rowCount + 1, CountWorksheetRows(stream));
        stream.Position = 0;
        using var workbook = new XLWorkbook(stream);
        var sheet = Assert.Single(workbook.Worksheets);
        Assert.Equal("Respuestas", sheet.Name);
        Assert.Equal(rowCount + 1, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal("VIS-000001", sheet.Cell(2, 1).GetString());
        Assert.Equal("VIS-010000", sheet.Cell(rowCount + 1, 1).GetString());
        Assert.Equal("=SUMA(A10)", sheet.Cell(11, 7).GetString());
        Assert.True(sheet.Cell(11, 7).Style.IncludeQuotePrefix);
        Assert.False(sheet.Cell(11, 7).HasFormula);
        Assert.Equal(122500m, sheet.Cell(rowCount + 1, 20).GetValue<decimal>());
        Assert.Equal("#,##0.00", sheet.Cell(rowCount + 1, 20).Style.NumberFormat.Format);
    }

    [Fact]
    public async Task WriteWorkbookStreamAsync_handles_hundred_thousand_rows_under_five_megabytes_and_cancellation()
    {
        const int rowCount = 100_000;
        TabularHeader[] headers = [new("N°"), new("Ítem"), new("Detalle"), new("Total (ARS)"), new("Fecha")];

        var peak = LiveMemoryPeak.Start();

        async IAsyncEnumerable<IReadOnlyList<TabularCell>> HundredThousandAsync()
        {
            var date = new DateOnly(2026, 12, 1);
            for (var index = 1; index <= rowCount; index++)
            {
                if (index % 10_000 == 0) peak.Sample();
                yield return
                [
                    new($"PED-{(index - 1) / 100 + 1:D6}"),
                    new(null, Number: ((index - 1) % 100) + 1),
                    new($"Producto {index}"),
                    new(null, Number: index * 0.5m, Format: "#,##0.00"),
                    new(null, Date: date, Format: "dd/mm/yyyy"),
                ];
            }
            await Task.CompletedTask;
        }

        await using (var stream = await TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", headers, HundredThousandAsync(), 200, Ct))
        {
            peak.Sample();
            Assert.Equal(rowCount + 1, CountWorksheetRows(stream));
        }

        peak.AssertUnder(MaxLiveMegabytes, "100.000 × 5");

        using var cts = new CancellationTokenSource();
        async IAsyncEnumerable<IReadOnlyList<TabularCell>> CancellingAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
        {
            for (var index = 1; index <= 500; index++)
            {
                token.ThrowIfCancellationRequested();
                if (index == 250) await cts.CancelAsync();
                yield return [new($"VIS-{index:D6}")];
            }
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => TabularSpreadsheet.WriteWorkbookStreamAsync("Respuestas", [new("N°")], CancellingAsync(cts.Token), 200, cts.Token));
    }

    internal static void AssertWorkbooksEqualCellByCell(XLWorkbook expectedBook, XLWorkbook actualBook)
    {
        Assert.Equal(expectedBook.Worksheets.Count, actualBook.Worksheets.Count);
        var expected = Assert.Single(expectedBook.Worksheets);
        var actual = Assert.Single(actualBook.Worksheets);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Row(1).Style.Font.Bold, actual.Row(1).Style.Font.Bold);

        var expectedLastRow = expected.LastRowUsed()?.RowNumber() ?? 0;
        var actualLastRow = actual.LastRowUsed()?.RowNumber() ?? 0;
        Assert.Equal(expectedLastRow, actualLastRow);

        var expectedLastCol = expected.LastColumnUsed()?.ColumnNumber() ?? 0;
        var actualLastCol = actual.LastColumnUsed()?.ColumnNumber() ?? 0;
        Assert.Equal(expectedLastCol, actualLastCol);

        for (var col = 1; col <= expectedLastCol; col++)
            Assert.Equal(expected.Column(col).Width, actual.Column(col).Width, precision: 6);

        for (var row = 1; row <= expectedLastRow; row++)
        {
            for (var col = 1; col <= expectedLastCol; col++)
            {
                var left = expected.Cell(row, col);
                var right = actual.Cell(row, col);
                var pos = $"fila {row}, columna {col} ({left.Address})";
                Assert.True(left.HasFormula == right.HasFormula, $"{pos}: HasFormula distinto");
                Assert.True(left.DataType == right.DataType, $"{pos}: DataType {left.DataType} != {right.DataType}");
                Assert.True(left.IsEmpty() == right.IsEmpty(), $"{pos}: IsEmpty distinto");
                Assert.True(left.Style.Font.Bold == right.Style.Font.Bold, $"{pos}: Bold distinto");
                Assert.True(left.Style.IncludeQuotePrefix == right.Style.IncludeQuotePrefix,
                    $"{pos}: IncludeQuotePrefix {left.Style.IncludeQuotePrefix} != {right.Style.IncludeQuotePrefix}");
                Assert.True(left.Style.Alignment.WrapText == right.Style.Alignment.WrapText, $"{pos}: WrapText distinto");
                Assert.Equal(NormalizeNumberFormat(left), NormalizeNumberFormat(right));

                switch (left.DataType)
                {
                    case XLDataType.Blank:
                        break;
                    case XLDataType.Text:
                        Assert.Equal(left.GetString(), right.GetString());
                        break;
                    case XLDataType.Number:
                        Assert.Equal(left.GetDouble(), right.GetDouble(), precision: 12);
                        break;
                    case XLDataType.Boolean:
                        Assert.Equal(left.GetBoolean(), right.GetBoolean());
                        break;
                    case XLDataType.DateTime:
                        Assert.True(Math.Abs((left.GetDateTime() - right.GetDateTime()).TotalMilliseconds) < 1.0,
                            $"{pos}: DateTime {left.GetDateTime():O} != {right.GetDateTime():O}");
                        break;
                    default:
                        Assert.Equal(left.Value.ToString(CultureInfo.InvariantCulture), right.Value.ToString(CultureInfo.InvariantCulture));
                        break;
                }
            }
        }
    }

    private static string NormalizeNumberFormat(IXLCell cell)
    {
        var format = cell.Style.NumberFormat.Format;
        return string.IsNullOrEmpty(format) || string.Equals(format, "General", StringComparison.OrdinalIgnoreCase)
            ? "General"
            : format;
    }

    private static void AssertValidOpenXml(Stream xlsxStream)
    {
        xlsxStream.Position = 0;
        using var document = SpreadsheetDocument.Open(xlsxStream, isEditable: false);
        var validator = new OpenXmlValidator(FileFormatVersions.Office2019);
        var errors = validator.Validate(document).Select(error => $"{error.Path?.XPath}: {error.Description}").ToArray();
        Assert.True(errors.Length == 0, "Errores de esquema OpenXML:" + Environment.NewLine + string.Join(Environment.NewLine, errors));
    }

    private static int CountWorksheetRows(Stream xlsxStream)
    {
        xlsxStream.Position = 0;
        using var zip = new ZipArchive(xlsxStream, ZipArchiveMode.Read, leaveOpen: true);
        var sheet = zip.GetEntry("xl/worksheets/sheet1.xml");
        Assert.NotNull(sheet);
        using var entry = sheet.Open();
        using var reader = XmlReader.Create(entry, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var rows = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "row") rows++;
        }
        return rows;
    }

    private static async IAsyncEnumerable<IReadOnlyList<TabularCell>> ToAsync(IEnumerable<IReadOnlyList<TabularCell>> rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows) yield return row;
    }
}

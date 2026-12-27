using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

/// <summary>Encabezado de una planilla exportada, con nota opcional en la celda.</summary>
internal sealed record TabularHeader(string Text, string? Note = null);

/// <summary>
/// Celda de una planilla tabular: texto, número, fecha, fecha y hora o sí/no. Al escribir, <see cref="Format"/> indica el formato de
/// número de Excel; al leer en modo tipado, un número o una fecha conservan su valor sin depender de la cultura. La fecha y hora y el
/// sí/no solo se escriben (el Excel de las respuestas, E15): al leer, quedan como antes.
/// </summary>
internal sealed record TabularCell(string? Text, decimal? Number = null, DateOnly? Date = null, string? Format = null,
    DateTime? Timestamp = null, bool? Boolean = null)
{
    public static TabularCell Blank { get; } = new((string?)null);

    public bool IsTableTotal { get; init; }
    public bool IsAmbiguousAggregate { get; init; }

    public bool IsBlank => Number is null && Date is null && Timestamp is null && Boolean is null && string.IsNullOrWhiteSpace(Text);

    public override string ToString() => nameof(TabularCell);
}

/// <summary>Fila leída de una planilla, con su número en el archivo (el encabezado es la 1).</summary>
internal sealed record TabularRow(int Number, IReadOnlyList<TabularCell> Cells)
{
    public bool IsTotalsRow { get; init; }

    public override string ToString() => nameof(TabularRow);
}

/// <summary>Topes técnicos de lectura para un archivo <c>.xlsx</c> o <c>.csv</c>.</summary>
internal sealed record TabularReadLimits(
    int MaxFileBytes,
    int MaxColumns,
    int MaxRows,
    long MaxCells,
    long MaxUncompressedBytes,
    int MaxEntries,
    int MaxSheets = SpreadsheetScanner.DefaultMaxSheets);

/// <summary>
/// Opciones de lectura de <see cref="TabularSpreadsheet"/> para adaptar las reglas de cada módulo sin duplicar la lectura
/// acotada, el escaneo ZIP/XLSX ni el parser CSV.
/// </summary>
internal sealed record TabularReadOptions(
    TabularReadLimits Limits,
    bool PreserveTypedCells,
    bool SkipBlankRows,
    bool FailWhenRowsExceedMax,
    bool RequireHeaderRow,
    bool ComputeSha256 = false)
{
    public bool IncludeFirstRowAsData { get; init; }
    public bool IdentifyTotals { get; init; }
}

internal enum TabularReadStatus
{
    Read,
    Invalid,
    OverLimits,
}

internal sealed record TabularReadResult(
    TabularReadStatus Status,
    string? SheetName,
    IReadOnlyList<string> Headers,
    IReadOnlyList<TabularRow> Rows,
    string? Sha256 = null)
{
    public static TabularReadResult Invalid { get; } = new(TabularReadStatus.Invalid, null, [], []);
    public static TabularReadResult OverLimits { get; } = new(TabularReadStatus.OverLimits, null, [], []);

    public override string ToString() => nameof(TabularReadResult);
}

/// <summary>
/// Lector y escritor tabular común para archivos <c>.xlsx</c> (ClosedXML) y <c>.csv</c> (UTF-8 estricto, separadores coma,
/// punto y coma o tabulación, con comillas dobles y saltos de línea dentro de campos). Encapsula toda interacción con ClosedXML
/// dentro de <c>Infrastructure.Spreadsheets</c>: lee el stream con tope vía <see cref="SpreadsheetScanner.ReadBoundedAsync"/>,
/// escanea el paquete <c>.xlsx</c> con <see cref="SpreadsheetScanner.ScanXlsx"/> antes de abrir <see cref="XLWorkbook"/>,
/// toma el valor guardado de las fórmulas sin evaluarlas y protege las celdas escritas con <see cref="SpreadsheetCellText"/>.
/// </summary>
internal static partial class TabularSpreadsheet
{
    internal const string DateFormat = "yyyy-mm-dd";
    internal const string TimestampFormat = "yyyy-mm-dd hh:mm";

    private static readonly char[] CsvSeparators = [',', ';', '\t'];

    [GeneratedRegex(@"^\s*=?\s*(?:ROUND\s*\(\s*)?(?:_xlfn\.)?(?:SUM|SUBTOTAL|AGGREGATE)\s*\((?<args>[^()]+)\)(?:\s*[,;]\s*[+-]?[0-9]+\s*\))?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AggregateFunctionRegex();

    [GeneratedRegex(@"(?:^|[,;])\s*\$?(?<column>[A-Za-z]{1,3})\$?(?<row>[0-9]{1,7})\s*(?=[,;]|$)",
        RegexOptions.CultureInvariant)]
    private static partial Regex CellArgumentRegex();

    [GeneratedRegex(@"(?<![!A-Za-z0-9_'])\$?(?<c1>[A-Za-z]{1,3})\$?(?<r1>\d+)\s*:\s*\$?(?<c2>[A-Za-z]{1,3})\$?(?<r2>\d+)",
        RegexOptions.CultureInvariant)]
    private static partial Regex SameSheetRangeRegex();

    /// <summary>
    /// Escribe un libro <c>.xlsx</c> de una hoja por partes sobre un archivo temporal que se elimina al cerrarse, midiendo el ancho
    /// de columnas con las primeras <paramref name="sizedRows"/> filas y protegiendo los textos contra inyección de fórmulas.
    /// No admite notas en los encabezados. Quien recibe el stream es responsable de cerrarlo.
    /// </summary>
    internal static Task<Stream> WriteWorkbookStreamAsync(
        string sheetName,
        IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows,
        int sizedRows,
        CancellationToken ct) =>
        StreamingWorkbookWriter.WriteAsync(sheetName, headers, rows, sizedRows, ct);

    /// <summary>
    /// Escribe un libro <c>.xlsx</c> de una hoja con encabezados en negrita (y nota opcional), celdas tipadas y protección
    /// contra inyección de fórmulas.
    /// </summary>
    internal static async Task<byte[]> WriteWorkbookAsync(
        string sheetName,
        IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows,
        int? sizedRows,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);

        using var workbook = new XLWorkbook();
        var sheet = AddSheet(workbook, sheetName, headers);
        var number = 2;
        await foreach (var row in rows.WithCancellation(ct)) WriteRow(sheet, number++, row);

        if (sizedRows is { } cap) SizedColumns(sheet, headers, cap);
        else sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// El ancho que ClosedXML le da a cada columna mirando los encabezados y esas primeras filas, para que el libro que se escribe por
    /// partes salga igual que el que arma entero.
    /// </summary>
    internal static IReadOnlyList<double> MeasureColumns(string sheetName, IReadOnlyList<TabularHeader> headers,
        IReadOnlyList<IReadOnlyList<TabularCell>> firstRows, int sizedRows)
    {
        using var workbook = new XLWorkbook();
        var sheet = AddSheet(workbook, sheetName, headers);
        for (var index = 0; index < firstRows.Count; index++) WriteRow(sheet, index + 2, firstRows[index]);
        return [.. SizedColumns(sheet, headers, sizedRows).Select(column => column.Width)];
    }

    /// <summary>
    /// Escribe un <c>.csv</c> en UTF-8 con BOM, separado por <paramref name="separator"/> y con CRLF, para que Excel lo abra en
    /// cualquier cultura. Cada campo con el separador, comillas o un salto de línea va entre comillas; uno que empezaría una fórmula
    /// (<see cref="SpreadsheetCellText.NeedsQuotePrefix"/>) lleva un apóstrofo adelante, así queda como texto.
    /// </summary>
    internal static byte[] WriteCsv(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, char separator = ';')
    {
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        var text = new StringBuilder();
        void Line(IReadOnlyList<string> fields)
        {
            for (var index = 0; index < fields.Count; index++)
            {
                if (index > 0) text.Append(separator);
                var field = SpreadsheetCellText.NeedsQuotePrefix(fields[index]) ? "'" + fields[index] : fields[index];
                if (field.IndexOfAny([separator, '"', '\r', '\n']) >= 0) text.Append('"').Append(field.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
                else text.Append(field);
            }
            text.Append("\r\n");
        }
        Line(headers);
        foreach (var row in rows) Line(row);
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    /// <summary>
    /// Escribe un libro <c>.xlsx</c> simple de solo texto (como una plantilla descargable), con protección contra inyección de
    /// fórmulas en encabezados y celdas.
    /// </summary>
    internal static byte[] WriteTextWorkbook(string sheetName, IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);

        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet(sheetName);
        for (var column = 0; column < headers.Count; column++)
            SpreadsheetCellText.Write(sheet.Cell(1, column + 1), headers[column]);
        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            for (var column = 0; column < headers.Count; column++)
                SpreadsheetCellText.Write(sheet.Cell(rowIndex + 2, column + 1), column < row.Count ? row[column] : string.Empty);
        }

        sheet.Row(1).Style.Font.Bold = true;
        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    /// <summary>
    /// Lee un <c>.xlsx</c> o <c>.csv</c> desde un stream acotándolo al tope de bytes antes de procesarlo.
    /// </summary>
    internal static async Task<TabularReadResult> ReadAsync(string? fileName, Stream content, TabularReadOptions options,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(options);

        var extension = Path.GetExtension(fileName ?? string.Empty).ToUpperInvariant();
        if (extension is not (".XLSX" or ".CSV")) return TabularReadResult.Invalid;

        var bytes = await SpreadsheetScanner.ReadBoundedAsync(content, options.Limits.MaxFileBytes, ct);
        if (bytes is null) return TabularReadResult.OverLimits;

        var sha256 = options.ComputeSha256 ? Convert.ToHexStringLower(SHA256.HashData(bytes)) : null;
        try
        {
            return extension == ".XLSX"
                ? ReadWorkbook(bytes, options, sha256)
                : ReadCsv(bytes, options, sha256);
        }
        catch (SpreadsheetOverLimitsException) { return TabularReadResult.OverLimits; }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            return TabularReadResult.Invalid;
        }
    }

    private static IXLWorksheet AddSheet(XLWorkbook workbook, string sheetName, IReadOnlyList<TabularHeader> headers)
    {
        var sheet = workbook.AddWorksheet(sheetName);
        for (var column = 0; column < headers.Count; column++)
        {
            var header = headers[column];
            var cell = sheet.Cell(1, column + 1);
            SpreadsheetCellText.Write(cell, header.Text);
            if (header.Note is not null) cell.CreateComment().AddText(header.Note);
        }
        sheet.Row(1).Style.Font.Bold = true;
        return sheet;
    }

    private static void WriteRow(IXLWorksheet sheet, int number, IReadOnlyList<TabularCell> row)
    {
        for (var column = 0; column < row.Count; column++) WriteCell(sheet.Cell(number, column + 1), row[column]);
    }

    private static IXLColumns SizedColumns(IXLWorksheet sheet, IReadOnlyList<TabularHeader> headers, int sizedRows) =>
        sheet.Columns(1, Math.Max(1, headers.Count)).AdjustToContents(1, sizedRows);

    private static void WriteCell(IXLCell cell, TabularCell value)
    {
        if (value.Number is { } number)
        {
            cell.SetValue((double)number);
            cell.Style.NumberFormat.Format = value.Format ?? "General";
        }
        else if (value.Date is { } date)
        {
            cell.SetValue(date.ToDateTime(TimeOnly.MinValue));
            cell.Style.NumberFormat.Format = value.Format ?? DateFormat;
        }
        else if (value.Timestamp is { } timestamp)
        {
            cell.SetValue(timestamp);
            cell.Style.NumberFormat.Format = value.Format ?? TimestampFormat;
        }
        else if (value.Boolean is { } boolean)
        {
            cell.SetValue(boolean);
        }
        else if (value.Text is not null)
        {
            SpreadsheetCellText.Write(cell, value.Text);
        }
    }

    private static TabularReadResult ReadWorkbook(byte[] content, TabularReadOptions options, string? sha256)
    {
        var limits = options.Limits;
        using (var archive = new MemoryStream(content, writable: false))
            SpreadsheetScanner.ScanXlsx(archive, new SpreadsheetScanLimits(limits.MaxUncompressedBytes, limits.MaxCells,
                limits.MaxEntries, limits.MaxSheets));

        using var stream = new MemoryStream(content, writable: false);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.FirstOrDefault();
        if (sheet is null) return TabularReadResult.Invalid;

        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
        var width = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        if (options.RequireHeaderRow && (lastRow == 0 || width == 0)) return TabularReadResult.Invalid;
        if (width > limits.MaxColumns) return TabularReadResult.OverLimits;
        var firstDataRow = options.IncludeFirstRowAsData ? 1 : 2;
        if (options.FailWhenRowsExceedMax && lastRow - firstDataRow + 1 > limits.MaxRows) return TabularReadResult.OverLimits;

        var headers = Enumerable.Range(1, width)
            .Select(column => ReadCell(sheet.Cell(1, column), options.PreserveTypedCells).Text ?? string.Empty)
            .ToArray();
        var tables = options.IdentifyTotals ? ReadTableSpans(sheet) : [];
        var totalsByRow = tables.ToLookup(table => table.TotalsRow);
        var rows = new List<TabularRow>();
        for (var row = firstDataRow; row <= lastRow && (options.FailWhenRowsExceedMax || rows.Count <= limits.MaxRows); row++)
        {
            var cells = ReadWorkbookRowCells(sheet, row, width, options);
            if (!options.SkipBlankRows || !cells.All(cell => cell.IsBlank))
            {
                var onlyTotals = totalsByRow.Contains(row) && MarkTableTotals(totalsByRow[row], tables, row, cells);
                rows.Add(new TabularRow(row, cells) { IsTotalsRow = onlyTotals });
            }
        }

        return new TabularReadResult(TabularReadStatus.Read, sheet.Name, headers, rows, sha256);
    }

    private readonly record struct TableSpan(int FirstColumn, int LastColumn, int FirstDataRow, int LastDataRow, int? TotalsRow);

    private static TableSpan[] ReadTableSpans(IXLWorksheet sheet)
    {
        var list = new List<TableSpan>();
        foreach (var table in sheet.Tables)
        {
            var range = table.RangeAddress;
            var firstRow = range.FirstAddress.RowNumber + (table.ShowHeaderRow ? 1 : 0);
            var totalsRow = table.ShowTotalsRow && table.TotalsRow() is { } total ? total.RowNumber() : (int?)null;
            var lastRow = totalsRow is { } totalNumber ? totalNumber - 1 : range.LastAddress.RowNumber;
            list.Add(new TableSpan(range.FirstAddress.ColumnNumber, range.LastAddress.ColumnNumber, firstRow, lastRow, totalsRow));
        }
        return [.. list];
    }

    private static TabularCell[] ReadWorkbookRowCells(IXLWorksheet sheet, int row, int width, TabularReadOptions options)
    {
        var cells = new TabularCell[width];
        for (var column = 1; column <= width; column++)
        {
            var xlCell = sheet.Cell(row, column);
            var cell = ReadCell(xlCell, options.PreserveTypedCells);
            if (options.IdentifyTotals && cell.Number is not null && IsVerticalColumnAggregate(xlCell))
                cell = cell with { IsAmbiguousAggregate = true };
            cells[column - 1] = cell;
        }
        return cells;
    }

    // El intervalo declarado incluye las celdas vacías. Solo los datos de otra tabla
    // justifican conservar la fila, independientemente del tipo de la nota al costado.
    private static bool MarkTableTotals(IEnumerable<TableSpan> totals, TableSpan[] tables, int row, TabularCell[] cells)
    {
        foreach (var span in totals)
        {
            for (var column = span.FirstColumn; column <= Math.Min(span.LastColumn, cells.Length); column++)
                cells[column - 1] = cells[column - 1] with { IsTableTotal = true, IsAmbiguousAggregate = false };
        }

        for (var index = 0; index < cells.Length; index++)
        {
            var cell = cells[index];
            if (cell.IsBlank || cell.IsTableTotal) continue;
            if (IsInDataSpan(tables, row, index + 1)) return false;
        }
        return true;
    }

    private static bool IsInDataSpan(TableSpan[] tables, int row, int column)
    {
        for (var index = 0; index < tables.Length; index++)
        {
            var span = tables[index];
            if (row >= span.FirstDataRow && row <= span.LastDataRow && column >= span.FirstColumn && column <= span.LastColumn) return true;
        }
        return false;
    }

    private static bool IsVerticalColumnAggregate(IXLCell cell)
    {
        if (!cell.HasFormula) return false;
        var match = AggregateFunctionRegex().Match(cell.FormulaA1 ?? string.Empty);
        if (!match.Success) return false;
        var column = cell.Address.ColumnLetter;
        var row = cell.Address.RowNumber;
        var arguments = match.Groups["args"].Value;
        foreach (Match range in SameSheetRangeRegex().Matches(arguments))
        {
            if (!string.Equals(range.Groups["c1"].Value, column, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(range.Groups["c2"].Value, column, StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(range.Groups["r1"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var startRow)
                || !int.TryParse(range.Groups["r2"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var endRow))
                continue;
            var minRow = Math.Min(startRow, endRow);
            var maxRow = Math.Max(startRow, endRow);
            if (row < minRow || row > maxRow) return true;
        }
        // SUM(B2,B3) también agrupa filas. Una sola referencia con un ajuste
        // constante no alcanza para identificar una suma vertical.
        int? firstRow = null;
        foreach (Match argument in CellArgumentRegex().Matches(arguments))
        {
            if (!string.Equals(argument.Groups["column"].Value, column, StringComparison.OrdinalIgnoreCase)
                || !int.TryParse(argument.Groups["row"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var sourceRow)
                || sourceRow == row) continue;
            firstRow ??= sourceRow;
            if (sourceRow != firstRow) return true;
        }
        return false;
    }

    /// <summary>Una fórmula cuenta por su valor guardado, sin evaluarse; en modo tipado, números y fechas conservan su valor.</summary>
    private static TabularCell ReadCell(IXLCell cell, bool preserveTypedCells)
    {
        var value = cell.HasFormula ? cell.CachedValue : cell.Value;
        if (!preserveTypedCells)
        {
            return value.Type switch
            {
                XLDataType.Blank => TabularCell.Blank,
                XLDataType.Text => new TabularCell(value.GetText()),
                _ => new TabularCell(value.ToString(CultureInfo.InvariantCulture)),
            };
        }

        return value.Type switch
        {
            XLDataType.Blank => TabularCell.Blank,
            XLDataType.Text => new TabularCell(value.GetText()),
            XLDataType.Number when Math.Abs(value.GetNumber()) < 7.9e28 => new TabularCell(null, Number: (decimal)value.GetNumber()),
            XLDataType.DateTime => new TabularCell(null, Date: DateOnly.FromDateTime(value.GetDateTime())),
            _ => new TabularCell(value.ToString(CultureInfo.InvariantCulture)),
        };
    }

    /// <summary>UTF-8 estricto sin NUL; soporta separadores coma, punto y coma o tabulación y campos multilínea entre comillas.</summary>
    private static TabularReadResult ReadCsv(byte[] content, TabularReadOptions options, string? sha256)
    {
        var limits = options.Limits;
        var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(content);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        if (text.Contains('\0', StringComparison.Ordinal)) return TabularReadResult.Invalid;

        // Una primera línea más larga que el tope no pasa como registro: alcanza con mirar hasta ahí para elegir el separador.
        var head = text[..Math.Min(text.Length, SpreadsheetScanner.MaxCsvLineChars + 1)];
        var firstLine = head.Split('\n', 2)[0];
        var separator = CsvSeparators.MaxBy(candidate => firstLine.Count(character => character == candidate));

        string[]? headers = null;
        var rows = new List<TabularRow>();
        var dataRowsSeen = 0;
        var recordNumber = 0;
        long cells = 0;

        foreach (var record in ParseCsvRecords(text, separator, limits.MaxColumns))
        {
            recordNumber++;
            if (headers is null)
            {
                if (!options.IncludeFirstRowAsData)
                {
                    cells += record.Length;
                    if (cells > limits.MaxCells) throw new SpreadsheetOverLimitsException();
                }
                headers = [.. record.Select(value => value ?? string.Empty)];
                if (options.RequireHeaderRow && headers.All(string.IsNullOrWhiteSpace)) return TabularReadResult.Invalid;
                if (!options.IncludeFirstRowAsData) continue;
            }

            if (options.FailWhenRowsExceedMax)
            {
                if (dataRowsSeen >= limits.MaxRows) throw new SpreadsheetOverLimitsException();
            }
            else if (rows.Count > limits.MaxRows)
            {
                break;
            }

            dataRowsSeen++;
            cells += record.Length;
            if (cells > limits.MaxCells) throw new SpreadsheetOverLimitsException();

            var rowCells = record.Select(value => new TabularCell(value)).ToArray();
            if (!options.SkipBlankRows || !rowCells.All(cell => cell.IsBlank))
                rows.Add(new TabularRow(recordNumber, rowCells));
        }

        if (headers is null)
            return options.RequireHeaderRow
                ? TabularReadResult.Invalid
                : new TabularReadResult(TabularReadStatus.Read, null, [], [], sha256);

        return new TabularReadResult(TabularReadStatus.Read, null, headers, rows, sha256);
    }

    /// <summary>
    /// Los registros de un CSV: un campo entre comillas puede llevar el separador, comillas dobladas y saltos de línea. Un registro
    /// de más de <paramref name="maxColumns"/> columnas o de más de <see cref="SpreadsheetScanner.MaxCsvLineChars"/> caracteres
    /// corta la lectura ahí mismo, sin armarlo entero.
    /// </summary>
    private static IEnumerable<string?[]> ParseCsvRecords(string text, char separator, int maxColumns)
    {
        var fields = new List<string?>();
        var current = new StringBuilder();
        var quoted = false;
        var length = 0;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (!quoted && (character is '\r' or '\n'))
            {
                if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n') index++;
                fields.Add(Field(current));
                current.Clear();
                yield return [.. fields];
                fields.Clear();
                length = 0;
                continue;
            }
            if (++length > SpreadsheetScanner.MaxCsvLineChars) throw new SpreadsheetOverLimitsException();
            if (quoted)
            {
                if (character == '"' && index + 1 < text.Length && text[index + 1] == '"') { current.Append('"'); index++; length++; }
                else if (character == '"') quoted = false;
                else current.Append(character);
            }
            else if (character == '"') quoted = true;
            else if (character == separator)
            {
                // Después de este separador viene otro campo: con él, el registro pasaría de maxColumns.
                if (fields.Count + 1 == maxColumns) throw new SpreadsheetOverLimitsException();
                fields.Add(Field(current));
                current.Clear();
            }
            else current.Append(character);
        }
        if (current.Length > 0 || fields.Count > 0)
        {
            fields.Add(Field(current));
            yield return [.. fields];
        }
    }

    private static string? Field(StringBuilder value) => value.Length == 0 ? null : value.ToString();
}

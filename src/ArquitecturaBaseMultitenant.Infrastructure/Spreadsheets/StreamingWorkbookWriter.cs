using System.IO.Packaging;
using System.Xml;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;

namespace ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

/// <summary>
/// Escribe un libro <c>.xlsx</c> de una hoja fila por fila sobre un archivo temporal, para exportar miles de filas sin tener el libro
/// en memoria como ClosedXML. El XML lo escribe <see cref="OpenXmlWriter"/> y el paquete, <see cref="Package"/> en modo de solo
/// escritura: abierto también para lectura junta cada parte en memoria (con 100.000 × 20 celdas, 192 MB vivos contra 0,1 MB). Por eso
/// se termina una parte antes de crear la siguiente, y no se usa <c>SpreadsheetDocument</c>, que en ese modo no deja agregar partes.
/// </summary>
internal static class StreamingWorkbookWriter
{
    private const string RelationshipPrefix = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string ContentTypePrefix = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
    private const string SheetRelationshipId = "rId1";
    private const double MaxColumnWidth = 255;

    // Lo que el archivo suma al ancho que se ve en Excel; ClosedXML lo agrega solo al guardar.
    private const double ColumnWidthOffset = 0.710625;

    private static readonly Uri WorkbookUri = new("/xl/workbook.xml", UriKind.Relative);
    private static readonly Uri SheetUri = new("/xl/worksheets/sheet1.xml", UriKind.Relative);
    private static readonly Uri StylesUri = new("/xl/styles.xml", UriKind.Relative);
    private static readonly Uri SharedStringsUri = new("/xl/sharedStrings.xml", UriKind.Relative);

    /// <summary>
    /// Devuelve el temporal, que se borra al cerrarlo, posicionado al comienzo. Si se cancela o falla, lo cierra antes de propagar.
    /// </summary>
    internal static async Task<Stream> WriteAsync(string sheetName, IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows, int sizedRows, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);
        if (headers.Any(header => header.Note is not null))
            throw new ArgumentException("El libro por partes no escribe notas en los encabezados.", nameof(headers));

        var stream = PrivateFileBuffer.Create();
        try
        {
            await WritePackageAsync(stream, sheetName, headers, rows, sizedRows, ct);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync();
            throw;
        }
    }

    private static async Task WritePackageAsync(Stream target, string sheetName, IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows, int sizedRows, CancellationToken ct)
    {
        using var strings = new SharedStringBuffer();
        var styles = new WorkbookStyles();
        using var package = Package.Open(target, FileMode.Create, FileAccess.Write);
        package.CreateRelationship(WorkbookUri, TargetMode.Internal, RelationshipPrefix + "officeDocument");

        var workbook = CreatePart(package, WorkbookUri, "sheet.main+xml");
        workbook.CreateRelationship(SheetUri, TargetMode.Internal, RelationshipPrefix + "worksheet", SheetRelationshipId);
        workbook.CreateRelationship(StylesUri, TargetMode.Internal, RelationshipPrefix + "styles");
        workbook.CreateRelationship(SharedStringsUri, TargetMode.Internal, RelationshipPrefix + "sharedStrings");
        WriteWhole(workbook, new Workbook(new Sheets(new Sheet { Name = sheetName, SheetId = 1, Id = SheetRelationshipId })));

        await WriteSheetAsync(CreatePart(package, SheetUri, "worksheet+xml"), sheetName, headers, rows, sizedRows, styles, strings, ct);

        // Los estilos y los textos se conocen recién con la última fila.
        WriteWhole(CreatePart(package, StylesUri, "styles+xml"), styles.Build());
        await using var table = OpenToWrite(CreatePart(package, SharedStringsUri, "sharedStrings+xml"));
        await strings.CopyToAsync(table, ct);
    }

    private static async Task WriteSheetAsync(PackagePart part, string sheetName, IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows, int sizedRows, WorkbookStyles styles, SharedStringBuffer strings,
        CancellationToken ct)
    {
        // El ancho va antes que las filas: se juntan solo las que se miden, contando la de los encabezados.
        var sample = new List<IReadOnlyList<TabularCell>>();
        await using var source = rows.GetAsyncEnumerator(ct);
        while (sample.Count < sizedRows - 1 && await source.MoveNextAsync()) sample.Add(source.Current);

        await using var target = OpenToWrite(part);
        using var writer = OpenXmlWriter.Create(target);
        writer.WriteStartElement(new Worksheet());
        writer.WriteElement(ToColumns(TabularSpreadsheet.MeasureColumns(sheetName, headers, sample, sizedRows)));
        writer.WriteStartElement(new SheetData());

        var number = 1u;
        writer.WriteElement(new Row(headers.Select((header, column) => ToTextCell(header.Text, bold: true, styles, strings).At(column, 1)))
        {
            RowIndex = number,
            StyleIndex = styles.IndexOf(bold: true),
            CustomFormat = true,
        });
        foreach (var row in sample) writer.WriteElement(ToRow(row, ++number, styles, strings));
        while (await source.MoveNextAsync())
        {
            ct.ThrowIfCancellationRequested();
            writer.WriteElement(ToRow(source.Current, ++number, styles, strings));
        }

        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static Columns ToColumns(IReadOnlyList<double> widths) => new(widths.Select((width, index) => new Column
    {
        Min = (uint)index + 1,
        Max = (uint)index + 1,
        Width = Math.Clamp(width + ColumnWidthOffset, 0, MaxColumnWidth),
        CustomWidth = true,
    }));

    private static Row ToRow(IReadOnlyList<TabularCell> cells, uint number, WorkbookStyles styles, SharedStringBuffer strings)
    {
        var row = new Row { RowIndex = number };
        for (var column = 0; column < cells.Count; column++)
            if (ToCell(cells[column], styles, strings) is { } cell) row.AppendChild(cell.At(column, number));
        return row;
    }

    private static Cell? ToCell(TabularCell value, WorkbookStyles styles, SharedStringBuffer strings) => value switch
    {
        { Number: { } number } => ToNumberCell((double)number, value.Format, styles),
        { Date: { } date } => ToNumberCell(ToSerial(date.ToDateTime(TimeOnly.MinValue)), value.Format ?? TabularSpreadsheet.DateFormat, styles),
        { Timestamp: { } timestamp } => ToNumberCell(ToSerial(timestamp), value.Format ?? TabularSpreadsheet.TimestampFormat, styles),
        { Boolean: { } boolean } => new Cell { DataType = CellValues.Boolean, CellValue = new CellValue(boolean ? "1" : "0") },
        { Text: { } text } => ToTextCell(text, bold: false, styles, strings),
        _ => null,
    };

    // Al pasar a decimal quedan quince cifras: las que Excel guarda de un número y las que escribe ClosedXML.
    private static Cell ToNumberCell(double number, string? format, WorkbookStyles styles) =>
        new() { StyleIndex = styles.IndexOf(format), CellValue = new CellValue((decimal)number) };

    // La conversión de ClosedXML rechaza un texto más largo que el máximo de una celda, que Excel daría por archivo dañado, y un
    // texto con saltos de línea se ajusta a la celda, las dos cosas igual que en los libros que arma ClosedXML. En cambio, un apóstrofo
    // al principio queda como se escribió: ClosedXML lo toma por la marca de «esto es texto» y lo saca.
    private static Cell ToTextCell(string text, bool bold, WorkbookStyles styles, SharedStringBuffer strings) => new()
    {
        DataType = CellValues.SharedString,
        StyleIndex = styles.IndexOf(bold: bold, quotePrefix: SpreadsheetCellText.NeedsQuotePrefix(text),
            wrapText: text.Contains(Environment.NewLine, StringComparison.Ordinal)),
        CellValue = new CellValue(strings.Add(((XLCellValue)text).GetText())),
    };

    private static Cell At(this Cell cell, int column, uint row)
    {
        cell.CellReference = XLHelper.GetColumnLetterFromNumber(column + 1) + XmlConvert.ToString(row);
        return cell;
    }

    private static double ToSerial(DateTime value) => ((XLCellValue)value).GetUnifiedNumber();

    private static PackagePart CreatePart(Package package, Uri uri, string contentType) =>
        package.CreatePart(uri, ContentTypePrefix + contentType, CompressionOption.Fast);

    private static Stream OpenToWrite(PackagePart part) => part.GetStream(FileMode.Create, FileAccess.Write);

    private static void WriteWhole(PackagePart part, OpenXmlElement root)
    {
        using var target = OpenToWrite(part);
        using var writer = OpenXmlWriter.Create(target);
        writer.WriteElement(root);
    }
}

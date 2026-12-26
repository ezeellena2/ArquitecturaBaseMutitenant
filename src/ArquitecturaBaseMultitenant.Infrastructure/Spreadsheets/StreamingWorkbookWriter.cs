using System.IO.Compression;
using System.Text;
using System.Xml;
using ArquitecturaBaseMultitenant.Infrastructure.Files;

namespace ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

/// <summary>
/// Escribe un libro <c>.xlsx</c> de una hoja por partes directamente en un archivo temporal (<see cref="PrivateFileBuffer"/>)
/// usando <see cref="ZipArchiveMode.Create"/> y <see cref="XmlWriter"/>, para exportar hasta decenas de miles de filas con memoria
/// acotada en lugar de construir el libro entero en memoria con ClosedXML. Mide el ancho de columnas sobre las primeras filas,
/// registra los formatos de número y fecha al paso, escribe la tabla de cadenas compartidas en un temporal acotado y cierra
/// <c>styles.xml</c> y <c>sharedStrings.xml</c> al terminar la hoja.
/// </summary>
internal static class StreamingWorkbookWriter
{
    private const int DefaultSizedRows = 200;
    private const int FlushThresholdBytes = 32 * 1024;
    private const int BufferCapacityBytes = 64 * 1024;
    private const double MinColumnWidth = 8.43;
    private const double MaxColumnWidth = 80.0;
    private const string HexDigits = "0123456789ABCDEF";
    private const string MainNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string OfficeDocumentRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string WorksheetRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet";
    private const string StylesRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles";
    private const string SharedStringsRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings";
    private const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string WorksheetContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";
    private const string StylesContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";
    private const string SharedStringsContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Encoding = Utf8NoBom,
        OmitXmlDeclaration = false,
        CloseOutput = false,
        CheckCharacters = true,
        NewLineChars = "\n",
        NewLineHandling = NewLineHandling.Replace,
    };

    private static readonly XmlWriterSettings FragmentXmlSettings = new()
    {
        Encoding = Utf8NoBom,
        OmitXmlDeclaration = true,
        CloseOutput = false,
        CheckCharacters = true,
        ConformanceLevel = ConformanceLevel.Fragment,
        NewLineChars = "\n",
        NewLineHandling = NewLineHandling.Replace,
    };

    /// <summary>
    /// Arma el paquete <c>.xlsx</c> por partes sobre un archivo temporal que se elimina al cerrarlo y devuelve el stream
    /// posicionado al comienzo. Si se cancela o falla durante la escritura, cierra y descarta el temporal antes de propagar.
    /// </summary>
    internal static async Task<Stream> WriteAsync(
        string sheetName,
        IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows,
        int? sizedRows,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sheetName);
        ArgumentNullException.ThrowIfNull(headers);
        ArgumentNullException.ThrowIfNull(rows);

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

    private static async Task WritePackageAsync(
        Stream target,
        string sheetName,
        IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows,
        int? sizedRows,
        CancellationToken ct)
    {
        var styles = new StyleRegistry();
        await using var strings = new SharedStringWriter();
        using var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true);
        await WriteWorksheetEntryAsync(zip, headers, rows, sizedRows, styles, strings, ct);
        var hasStrings = strings.EntryCount > 0;
        if (hasStrings) await strings.WriteZipEntryAsync(zip, ct);
        await WriteSmallXmlEntryAsync(zip, "xl/styles.xml", xml => styles.WriteStylesXml(xml), ct);
        await WriteSmallXmlEntryAsync(zip, "xl/workbook.xml", xml => WriteWorkbookXml(xml, sheetName), ct);
        await WriteSmallXmlEntryAsync(zip, "xl/_rels/workbook.xml.rels", xml => WriteWorkbookRelsXml(xml, hasStrings), ct);
        await WriteSmallXmlEntryAsync(zip, "_rels/.rels", WriteRootRelsXml, ct);
        await WriteSmallXmlEntryAsync(zip, "[Content_Types].xml", xml => WriteContentTypesXml(xml, hasStrings), ct);
    }

    private static async Task WriteWorksheetEntryAsync(
        ZipArchive zip,
        IReadOnlyList<TabularHeader> headers,
        IAsyncEnumerable<IReadOnlyList<TabularCell>> rows,
        int? sizedRows,
        StyleRegistry styles,
        SharedStringWriter strings,
        CancellationToken ct)
    {
        var sampleLimit = Math.Max(0, (sizedRows ?? DefaultSizedRows) - 1);
        var sampleRows = new List<IReadOnlyList<TabularCell>>(Math.Min(sampleLimit, DefaultSizedRows));
        await using var enumerator = rows.GetAsyncEnumerator(ct);
        while (sampleRows.Count < sampleLimit && await enumerator.MoveNextAsync())
            sampleRows.Add(enumerator.Current);

        var columnWidths = ComputeColumnWidths(headers, sampleRows);
        var columnNames = BuildColumnNames(columnWidths.Length);
        var entry = zip.CreateEntry("xl/worksheets/sheet1.xml", CompressionLevel.Fastest);
        await using var entryStream = entry.Open();
        using var chunk = new MemoryStream(BufferCapacityBytes);
        using (var xml = XmlWriter.Create(chunk, XmlSettings))
        {
            xml.WriteStartDocument();
            xml.WriteStartElement("worksheet", MainNamespace);
            WriteColumns(xml, columnWidths);
            xml.WriteStartElement("sheetData");
            WriteHeaderRow(xml, headers, columnNames, strings);

            var rowNumber = 2;
            foreach (var row in sampleRows)
            {
                WriteDataRow(xml, rowNumber++, row, styles, strings, columnNames);
                await FlushIfNeededAsync(xml, chunk, entryStream, strings, ct);
            }

            sampleRows.Clear();
            sampleRows.TrimExcess();

            while (await enumerator.MoveNextAsync())
            {
                WriteDataRow(xml, rowNumber++, enumerator.Current, styles, strings, columnNames);
                await FlushIfNeededAsync(xml, chunk, entryStream, strings, ct);
            }

            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndDocument();
            xml.Flush();
        }

        await FlushBufferAsync(chunk, entryStream, ct);
        await strings.FlushPendingAsync(ct);
    }

    private static async Task FlushIfNeededAsync(XmlWriter xml, MemoryStream chunk, Stream entryStream,
        SharedStringWriter strings, CancellationToken ct)
    {
        if (chunk.Length >= FlushThresholdBytes)
        {
            xml.Flush();
            await FlushBufferAsync(chunk, entryStream, ct);
        }
        await strings.FlushIfNeededAsync(ct);
    }

    private static async Task FlushBufferAsync(MemoryStream chunk, Stream entryStream, CancellationToken ct)
    {
        if (chunk.Length == 0) return;
        await entryStream.WriteAsync(chunk.GetBuffer().AsMemory(0, (int)chunk.Length), ct);
        chunk.SetLength(0);
    }

    private static void WriteColumns(XmlWriter xml, double[] widths)
    {
        if (widths.Length == 0) return;
        xml.WriteStartElement("cols");
        for (var index = 0; index < widths.Length; index++)
        {
            var col = XmlConvert.ToString(index + 1);
            var width = Math.Round(widths[index], 2, MidpointRounding.AwayFromZero);
            xml.WriteStartElement("col");
            xml.WriteAttributeString("min", col);
            xml.WriteAttributeString("max", col);
            xml.WriteAttributeString("width", XmlConvert.ToString(width));
            xml.WriteAttributeString("customWidth", "1");
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    }

    private static void WriteHeaderRow(XmlWriter xml, IReadOnlyList<TabularHeader> headers, string[] columnNames,
        SharedStringWriter strings)
    {
        xml.WriteStartElement("row");
        xml.WriteAttributeString("r", "1");
        xml.WriteAttributeString("s", StyleRegistry.BoldStyleText);
        xml.WriteAttributeString("customFormat", "1");
        for (var column = 0; column < headers.Count; column++)
        {
            var text = headers[column].Text ?? string.Empty;
            var style = SpreadsheetCellText.NeedsQuotePrefix(text)
                ? StyleRegistry.BoldQuotePrefixStyleText
                : StyleRegistry.BoldStyleText;
            WriteSharedStringCell(xml, ColumnRef(column, columnNames), "1", style, strings.Add(text));
        }
        xml.WriteEndElement();
    }

    private static void WriteDataRow(
        XmlWriter xml,
        int rowNumber,
        IReadOnlyList<TabularCell> row,
        StyleRegistry styles,
        SharedStringWriter strings,
        string[] columnNames)
    {
        string? rowText = null;
        for (var column = 0; column < row.Count; column++)
        {
            var cell = row[column];
            if (!HasValue(cell)) continue;
            if (rowText is null)
            {
                rowText = XmlConvert.ToString(rowNumber);
                xml.WriteStartElement("row");
                xml.WriteAttributeString("r", rowText);
            }
            WriteCell(xml, ColumnRef(column, columnNames), rowText, cell, styles, strings);
        }

        if (rowText is not null) xml.WriteEndElement();
    }

    private static bool HasValue(TabularCell cell) =>
        cell.Number is not null || cell.Date is not null || cell.Timestamp is not null
        || cell.Boolean is not null || cell.Text is not null;

    private static void WriteCell(XmlWriter xml, string columnLetters, string rowText, TabularCell value,
        StyleRegistry styles, SharedStringWriter strings)
    {
        if (value.Number is { } number)
        {
            var numeric = (double)number;
            if (numeric == 0d) numeric = 0d;
            WriteNumericCell(xml, columnLetters, rowText, styles.ForFormat(value.Format), numeric);
        }
        else if (value.Date is { } date)
        {
            var serial = ToExcelSerialDate(date.ToDateTime(TimeOnly.MinValue));
            WriteNumericCell(xml, columnLetters, rowText, styles.ForFormat(value.Format ?? "yyyy-mm-dd"), serial);
        }
        else if (value.Timestamp is { } timestamp)
        {
            var serial = ToExcelSerialDate(timestamp);
            WriteNumericCell(xml, columnLetters, rowText, styles.ForFormat(value.Format ?? "yyyy-mm-dd hh:mm"), serial);
        }
        else if (value.Boolean is { } boolean)
        {
            xml.WriteStartElement("c");
            WriteCellRef(xml, columnLetters, rowText);
            xml.WriteAttributeString("t", "b");
            xml.WriteElementString("v", boolean ? "1" : "0");
            xml.WriteEndElement();
        }
        else if (value.Text is not null)
        {
            var style = SpreadsheetCellText.NeedsQuotePrefix(value.Text)
                ? StyleRegistry.QuotePrefixStyleText
                : null;
            WriteSharedStringCell(xml, columnLetters, rowText, style, strings.Add(value.Text));
        }
    }

    private static void WriteNumericCell(XmlWriter xml, string columnLetters, string rowText, string? styleIndex, double value)
    {
        xml.WriteStartElement("c");
        WriteCellRef(xml, columnLetters, rowText);
        if (styleIndex is not null) xml.WriteAttributeString("s", styleIndex);
        xml.WriteElementString("v", XmlConvert.ToString(value));
        xml.WriteEndElement();
    }

    private static void WriteSharedStringCell(XmlWriter xml, string columnLetters, string rowText, string? styleIndex,
        string sharedStringIndex)
    {
        xml.WriteStartElement("c");
        WriteCellRef(xml, columnLetters, rowText);
        if (styleIndex is not null) xml.WriteAttributeString("s", styleIndex);
        xml.WriteAttributeString("t", "s");
        xml.WriteElementString("v", sharedStringIndex);
        xml.WriteEndElement();
    }

    private static void WriteCellRef(XmlWriter xml, string columnLetters, string rowText)
    {
        xml.WriteStartAttribute("r");
        xml.WriteString(columnLetters);
        xml.WriteString(rowText);
        xml.WriteEndAttribute();
    }

    // Excel cuenta 1900 como año bisiesto (60 = 29/02/1900); las fechas anteriores al 1/03/1900 restan 1 sobre ToOADate().
    private static double ToExcelSerialDate(DateTime value)
    {
        var serial = value.ToOADate();
        return serial < 61d ? serial - 1d : serial;
    }

    private static bool NeedsSpacePreserve(string text) =>
        text.Length > 0
        && (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1])
            || text.AsSpan().IndexOfAny('\n', '\r', '\t') >= 0);

    // Codifica caracteres inválidos para XML 1.0 y secuencias literales «_xHHHH_» según ECMA-376 ST_Xstring.
    internal static string EncodeXmlString(string value)
    {
        StringBuilder? encoded = null;
        var lastCopied = 0;
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsHighSurrogate(character) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                index++;
                continue;
            }

            if (IsEscapeMarker(value, index))
            {
                encoded ??= new StringBuilder(value.Length + 16);
                encoded.Append(value, lastCopied, index - lastCopied).Append("_x005F_");
                lastCopied = index + 1;
                continue;
            }

            if (!IsInvalidXmlChar(character)) continue;
            encoded ??= new StringBuilder(value.Length + 16);
            encoded.Append(value, lastCopied, index - lastCopied)
                .Append("_x")
                .Append(HexDigits[(character >> 12) & 0xF])
                .Append(HexDigits[(character >> 8) & 0xF])
                .Append(HexDigits[(character >> 4) & 0xF])
                .Append(HexDigits[character & 0xF])
                .Append('_');
            lastCopied = index + 1;
        }

        if (encoded is null) return value;
        encoded.Append(value, lastCopied, value.Length - lastCopied);
        return encoded.ToString();
    }

    private static bool IsInvalidXmlChar(char character) =>
        (character < 0x20 && character is not ('\t' or '\n' or '\r'))
        || character is '\uFFFE' or '\uFFFF'
        || char.IsSurrogate(character);

    private static bool IsEscapeMarker(string value, int index) =>
        index + 6 < value.Length
        && value[index] == '_'
        && value[index + 1] == 'x'
        && value[index + 6] == '_'
        && IsHexDigit(value[index + 2])
        && IsHexDigit(value[index + 3])
        && IsHexDigit(value[index + 4])
        && IsHexDigit(value[index + 5]);

    private static bool IsHexDigit(char c) =>
        c is (>= '0' and <= '9') or (>= 'A' and <= 'F') or (>= 'a' and <= 'f');

    private static double[] ComputeColumnWidths(IReadOnlyList<TabularHeader> headers, IReadOnlyList<IReadOnlyList<TabularCell>> sampleRows)
    {
        var columnCount = headers.Count;
        foreach (var row in sampleRows)
        {
            if (row.Count > columnCount) columnCount = row.Count;
        }
        if (columnCount == 0) return [];

        var widths = new double[columnCount];
        Array.Fill(widths, MinColumnWidth);
        for (var column = 0; column < headers.Count; column++)
            widths[column] = Math.Max(widths[column], MeasureTextWidth(headers[column].Text) * 1.1 + 3.0);

        foreach (var row in sampleRows)
        {
            for (var column = 0; column < row.Count; column++)
                widths[column] = Math.Max(widths[column], MeasureCellWidth(row[column]));
        }

        for (var column = 0; column < widths.Length; column++)
            widths[column] = Math.Clamp(widths[column], MinColumnWidth, MaxColumnWidth);
        return widths;
    }

    private static double MeasureCellWidth(TabularCell cell)
    {
        if (cell.Number is { } number)
        {
            var digits = XmlConvert.ToString(number).Length;
            return Math.Max(digits + digits / 3, cell.Format?.Length ?? 0) + 2.5;
        }
        if (cell.Date is not null) return (cell.Format ?? "yyyy-mm-dd").Length + 2.5;
        if (cell.Timestamp is not null) return (cell.Format ?? "yyyy-mm-dd hh:mm").Replace("\\", string.Empty, StringComparison.Ordinal).Length + 2.5;
        if (cell.Boolean is not null) return 7.5;
        return cell.Text is not null ? MeasureTextWidth(cell.Text) + 2.5 : MinColumnWidth;
    }

    private static double MeasureTextWidth(string? text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var longest = 0;
        var current = 0;
        foreach (var character in text)
        {
            if (character is '\r' or '\n')
            {
                if (current > longest) longest = current;
                current = 0;
            }
            else
            {
                current++;
            }
        }
        return Math.Min(Math.Max(longest, current), MaxColumnWidth);
    }

    private static string[] BuildColumnNames(int count)
    {
        var names = new string[count];
        for (var index = 0; index < count; index++) names[index] = ColumnLetters(index + 1);
        return names;
    }

    private static string ColumnRef(int columnIndex, string[] columnNames) =>
        columnIndex < columnNames.Length ? columnNames[columnIndex] : ColumnLetters(columnIndex + 1);

    internal static string ColumnLetters(int oneBasedColumn)
    {
        Span<char> buffer = stackalloc char[4];
        var position = buffer.Length;
        var current = oneBasedColumn;
        while (current > 0)
        {
            current--;
            buffer[--position] = (char)('A' + (current % 26));
            current /= 26;
        }
        return new string(buffer[position..]);
    }

    private static async Task WriteSmallXmlEntryAsync(ZipArchive zip, string entryName, Action<XmlWriter> write, CancellationToken ct)
    {
        using var buffer = new MemoryStream(1024);
        using (var xml = XmlWriter.Create(buffer, XmlSettings))
        {
            xml.WriteStartDocument();
            write(xml);
            xml.WriteEndDocument();
            xml.Flush();
        }
        var entry = zip.CreateEntry(entryName, CompressionLevel.Fastest);
        await using var entryStream = entry.Open();
        await entryStream.WriteAsync(buffer.GetBuffer().AsMemory(0, (int)buffer.Length), ct);
    }

    private static void WriteWorkbookXml(XmlWriter xml, string sheetName)
    {
        xml.WriteStartElement("workbook", MainNamespace);
        xml.WriteAttributeString("xmlns", "r", null, RelationshipsNamespace);
        xml.WriteStartElement("sheets");
        xml.WriteStartElement("sheet");
        xml.WriteAttributeString("name", sheetName);
        xml.WriteAttributeString("sheetId", "1");
        xml.WriteAttributeString("r", "id", RelationshipsNamespace, "rId1");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteWorkbookRelsXml(XmlWriter xml, bool hasStrings)
    {
        xml.WriteStartElement("Relationships", PackageRelationshipsNamespace);
        WriteRelationship(xml, "rId1", WorksheetRelType, "worksheets/sheet1.xml");
        WriteRelationship(xml, "rId2", StylesRelType, "styles.xml");
        if (hasStrings) WriteRelationship(xml, "rId3", SharedStringsRelType, "sharedStrings.xml");
        xml.WriteEndElement();
    }

    private static void WriteRootRelsXml(XmlWriter xml)
    {
        xml.WriteStartElement("Relationships", PackageRelationshipsNamespace);
        WriteRelationship(xml, "rId1", OfficeDocumentRelType, "xl/workbook.xml");
        xml.WriteEndElement();
    }

    private static void WriteRelationship(XmlWriter xml, string id, string type, string target)
    {
        xml.WriteStartElement("Relationship");
        xml.WriteAttributeString("Id", id);
        xml.WriteAttributeString("Type", type);
        xml.WriteAttributeString("Target", target);
        xml.WriteEndElement();
    }

    private static void WriteContentTypesXml(XmlWriter xml, bool hasStrings)
    {
        xml.WriteStartElement("Types", ContentTypesNamespace);
        WriteDefaultContentType(xml, "rels", "application/vnd.openxmlformats-package.relationships+xml");
        WriteDefaultContentType(xml, "xml", "application/xml");
        WriteOverrideContentType(xml, "/xl/workbook.xml", WorkbookContentType);
        WriteOverrideContentType(xml, "/xl/worksheets/sheet1.xml", WorksheetContentType);
        WriteOverrideContentType(xml, "/xl/styles.xml", StylesContentType);
        if (hasStrings) WriteOverrideContentType(xml, "/xl/sharedStrings.xml", SharedStringsContentType);
        xml.WriteEndElement();
    }

    private static void WriteDefaultContentType(XmlWriter xml, string extension, string contentType)
    {
        xml.WriteStartElement("Default");
        xml.WriteAttributeString("Extension", extension);
        xml.WriteAttributeString("ContentType", contentType);
        xml.WriteEndElement();
    }

    private static void WriteOverrideContentType(XmlWriter xml, string partName, string contentType)
    {
        xml.WriteStartElement("Override");
        xml.WriteAttributeString("PartName", partName);
        xml.WriteAttributeString("ContentType", contentType);
        xml.WriteEndElement();
    }

    /// <summary>
    /// Escribe la tabla <c>xl/sharedStrings.xml</c> en un archivo temporal propio con una caché acotada para deduplicar textos
    /// repetidos sin retener cadenas únicas en memoria, y conserva el mismo comportamiento de saltos de línea que ClosedXML.
    /// </summary>
    private sealed class SharedStringWriter : IAsyncDisposable
    {
        private const int MaxCachedStrings = 4_096;
        private static readonly byte[] FooterBytes = "</sst>"u8.ToArray();

        private readonly Dictionary<string, string> _cache = new(StringComparer.Ordinal);
        private readonly MemoryStream _chunk = new(BufferCapacityBytes);
        private readonly XmlWriter _xml;
        private FileStream? _file;
        private int _entryCount;
        private int _referenceCount;

        internal SharedStringWriter()
        {
            _xml = XmlWriter.Create(_chunk, FragmentXmlSettings);
        }

        internal int EntryCount => _entryCount;

        internal string Add(string value)
        {
            _referenceCount++;
            if (_cache.TryGetValue(value, out var existing)) return existing;

            var indexText = XmlConvert.ToString(_entryCount++);
            var encoded = EncodeXmlString(value);
            _xml.WriteStartElement("si");
            _xml.WriteStartElement("t");
            if (NeedsSpacePreserve(encoded)) _xml.WriteAttributeString("xml", "space", null, "preserve");
            _xml.WriteString(encoded);
            _xml.WriteEndElement();
            _xml.WriteEndElement();

            if (_cache.Count < MaxCachedStrings) _cache[value] = indexText;
            return indexText;
        }

        internal async Task FlushIfNeededAsync(CancellationToken ct)
        {
            if (_chunk.Length < FlushThresholdBytes) return;
            await FlushPendingAsync(ct);
        }

        internal async Task FlushPendingAsync(CancellationToken ct)
        {
            _xml.Flush();
            if (_chunk.Length == 0) return;
            _file ??= PrivateFileBuffer.Create();
            await _file.WriteAsync(_chunk.GetBuffer().AsMemory(0, (int)_chunk.Length), ct);
            _chunk.SetLength(0);
        }

        internal async Task WriteZipEntryAsync(ZipArchive zip, CancellationToken ct)
        {
            await FlushPendingAsync(ct);
            var entry = zip.CreateEntry("xl/sharedStrings.xml", CompressionLevel.Fastest);
            await using var entryStream = entry.Open();
            var header = string.Concat(
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><sst xmlns=\"", MainNamespace,
                "\" count=\"", XmlConvert.ToString(_referenceCount),
                "\" uniqueCount=\"", XmlConvert.ToString(_entryCount), "\">");
            await entryStream.WriteAsync(Utf8NoBom.GetBytes(header), ct);
            if (_file is not null)
            {
                _file.Position = 0;
                await _file.CopyToAsync(entryStream, PrivateFileBuffer.BufferSize, ct);
            }
            await entryStream.WriteAsync(FooterBytes, ct);
        }

        public async ValueTask DisposeAsync()
        {
            _xml.Dispose();
            await _chunk.DisposeAsync();
            if (_file is not null) await _file.DisposeAsync();
        }
    }

    /// <summary>
    /// Registra al paso cada formato de número o fecha que aparece al escribir la hoja y genera <c>xl/styles.xml</c> al final
    /// con los índices de estilo ya referenciados por cada celda.
    /// </summary>
    private sealed class StyleRegistry
    {
        internal const string BoldStyleText = "1";
        internal const string QuotePrefixStyleText = "2";
        internal const string BoldQuotePrefixStyleText = "3";

        private const int FirstCustomNumFmtId = 164;
        private const int FirstFormatStyleIndex = 4;

        private readonly Dictionary<string, string> _styleByFormat = new(StringComparer.Ordinal);
        private readonly List<(int NumFmtId, string FormatCode)> _customFormats = [];

        internal string? ForFormat(string? format)
        {
            if (string.IsNullOrWhiteSpace(format) || string.Equals(format, "General", StringComparison.OrdinalIgnoreCase))
                return null;
            if (_styleByFormat.TryGetValue(format, out var existing)) return existing;

            var numFmtId = FirstCustomNumFmtId + _customFormats.Count;
            var styleText = XmlConvert.ToString(FirstFormatStyleIndex + _customFormats.Count);
            _customFormats.Add((numFmtId, format));
            _styleByFormat[format] = styleText;
            return styleText;
        }

        internal void WriteStylesXml(XmlWriter xml)
        {
            xml.WriteStartElement("styleSheet", MainNamespace);
            WriteNumberFormats(xml);
            WriteFonts(xml);
            WriteFills(xml);
            WriteBorders(xml);
            WriteCellStyleXfs(xml);
            WriteCellXfs(xml);
            WriteCellStyles(xml);
            xml.WriteEndElement();
        }

        private void WriteNumberFormats(XmlWriter xml)
        {
            if (_customFormats.Count == 0) return;
            xml.WriteStartElement("numFmts");
            xml.WriteAttributeString("count", XmlConvert.ToString(_customFormats.Count));
            foreach (var (id, formatCode) in _customFormats)
            {
                xml.WriteStartElement("numFmt");
                xml.WriteAttributeString("numFmtId", XmlConvert.ToString(id));
                xml.WriteAttributeString("formatCode", formatCode);
                xml.WriteEndElement();
            }
            xml.WriteEndElement();
        }

        private static void WriteFonts(XmlWriter xml)
        {
            xml.WriteStartElement("fonts");
            xml.WriteAttributeString("count", "2");
            WriteFont(xml, bold: false);
            WriteFont(xml, bold: true);
            xml.WriteEndElement();
        }

        private static void WriteFont(XmlWriter xml, bool bold)
        {
            xml.WriteStartElement("font");
            if (bold) xml.WriteElementString("b", string.Empty);
            xml.WriteStartElement("sz");
            xml.WriteAttributeString("val", "11");
            xml.WriteEndElement();
            xml.WriteStartElement("name");
            xml.WriteAttributeString("val", "Calibri");
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        private static void WriteFills(XmlWriter xml)
        {
            xml.WriteStartElement("fills");
            xml.WriteAttributeString("count", "2");
            WritePatternFill(xml, "none");
            WritePatternFill(xml, "gray125");
            xml.WriteEndElement();
        }

        private static void WritePatternFill(XmlWriter xml, string patternType)
        {
            xml.WriteStartElement("fill");
            xml.WriteStartElement("patternFill");
            xml.WriteAttributeString("patternType", patternType);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        private static void WriteBorders(XmlWriter xml)
        {
            xml.WriteStartElement("borders");
            xml.WriteAttributeString("count", "1");
            xml.WriteStartElement("border");
            xml.WriteElementString("left", string.Empty);
            xml.WriteElementString("right", string.Empty);
            xml.WriteElementString("top", string.Empty);
            xml.WriteElementString("bottom", string.Empty);
            xml.WriteElementString("diagonal", string.Empty);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        private static void WriteCellStyleXfs(XmlWriter xml)
        {
            xml.WriteStartElement("cellStyleXfs");
            xml.WriteAttributeString("count", "1");
            WriteXf(xml, numFmtId: "0", fontId: "0", xfId: null, applyFont: false, applyNumberFormat: false, quotePrefix: false);
            xml.WriteEndElement();
        }

        private void WriteCellXfs(XmlWriter xml)
        {
            xml.WriteStartElement("cellXfs");
            xml.WriteAttributeString("count", XmlConvert.ToString(FirstFormatStyleIndex + _customFormats.Count));
            WriteXf(xml, "0", "0", "0", applyFont: false, applyNumberFormat: false, quotePrefix: false);
            WriteXf(xml, "0", "1", "0", applyFont: true, applyNumberFormat: false, quotePrefix: false);
            WriteXf(xml, "0", "0", "0", applyFont: false, applyNumberFormat: false, quotePrefix: true);
            WriteXf(xml, "0", "1", "0", applyFont: true, applyNumberFormat: false, quotePrefix: true);
            foreach (var (id, _) in _customFormats)
            {
                WriteXf(xml, XmlConvert.ToString(id), "0", "0", applyFont: false, applyNumberFormat: true, quotePrefix: false);
            }
            xml.WriteEndElement();
        }

        private static void WriteXf(XmlWriter xml, string numFmtId, string fontId, string? xfId, bool applyFont,
            bool applyNumberFormat, bool quotePrefix)
        {
            xml.WriteStartElement("xf");
            xml.WriteAttributeString("numFmtId", numFmtId);
            xml.WriteAttributeString("fontId", fontId);
            xml.WriteAttributeString("fillId", "0");
            xml.WriteAttributeString("borderId", "0");
            if (xfId is not null) xml.WriteAttributeString("xfId", xfId);
            if (applyNumberFormat) xml.WriteAttributeString("applyNumberFormat", "1");
            if (applyFont) xml.WriteAttributeString("applyFont", "1");
            if (quotePrefix) xml.WriteAttributeString("quotePrefix", "1");
            xml.WriteEndElement();
        }

        private static void WriteCellStyles(XmlWriter xml)
        {
            xml.WriteStartElement("cellStyles");
            xml.WriteAttributeString("count", "1");
            xml.WriteStartElement("cellStyle");
            xml.WriteAttributeString("name", "Normal");
            xml.WriteAttributeString("xfId", "0");
            xml.WriteAttributeString("builtinId", "0");
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
    }
}

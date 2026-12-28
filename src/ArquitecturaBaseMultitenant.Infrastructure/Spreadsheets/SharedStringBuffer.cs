using System.Text.RegularExpressions;
using System.Xml;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;

namespace ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

/// <summary>
/// Junta en un temporal los textos de un libro que se escribe por partes, porque su tabla va después de la hoja y no entra en memoria
/// con muchas filas. No van dentro de cada celda (<c>inlineStr</c>): ahí ClosedXML, que lee las planillas importadas, no
/// reconstruye los caracteres que XML no admite.
/// </summary>
internal sealed partial class SharedStringBuffer : IDisposable
{
    // Repite el índice de los textos cortos que más aparecen; con un tope, para que miles de textos distintos no queden vivos.
    private const int MaxRemembered = 4_096;
    private const int MaxRememberedLength = 256;

    private readonly Dictionary<string, string> _remembered = new(StringComparer.Ordinal);
    private readonly FileStream _file = PrivateFileBuffer.Create();
    private readonly XmlWriter _xml;
    private int _count;

    internal SharedStringBuffer()
    {
        // Al cerrarse deja abierto el temporal, que después se copia al paquete.
        _xml = XmlWriter.Create(_file);
        _xml.WriteStartElement("x", "sst", new SharedStringTable().NamespaceUri);
    }

    /// <summary>Guarda el texto y devuelve su lugar en la tabla, como va en la celda.</summary>
    internal string Add(string text)
    {
        if (_remembered.TryGetValue(text, out var known)) return known;
        var index = XmlConvert.ToString(_count++);
        new SharedStringItem(new Text(Encode(text)) { Space = SpaceProcessingModeValues.Preserve }).WriteTo(_xml);
        if (text.Length <= MaxRememberedLength && _remembered.Count < MaxRemembered) _remembered[text] = index;
        return index;
    }

    /// <summary>Cierra la tabla y la copia. Después no se agregan más textos.</summary>
    internal async Task CopyToAsync(Stream target, CancellationToken ct)
    {
        _xml.WriteEndElement();
        _xml.Dispose();
        _file.Position = 0;
        await _file.CopyToAsync(target, PrivateFileBuffer.BufferSize, ct);
    }

    public void Dispose()
    {
        _xml.Dispose();
        _file.Dispose();
    }

    // El formato escribe un carácter que XML no admite como «_xHHHH_», y el guion bajo de un texto que ya decía eso, como «_x005F_».
    private static string Encode(string text) => NeedsEscape().Replace(text, match => EscapeMark(match.Value[0]));

    private static string EscapeMark(char character) => "_x" + Convert.ToHexString([(byte)(character >> 8), (byte)character]) + "_";

    [GeneratedRegex(@"_(?=x[0-9A-Fa-f]{4}_)|[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]",
        RegexOptions.CultureInvariant)]
    private static partial Regex NeedsEscape();
}

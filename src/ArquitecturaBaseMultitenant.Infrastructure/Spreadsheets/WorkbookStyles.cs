using DocumentFormat.OpenXml.Spreadsheet;

namespace ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

/// <summary>
/// Numera los estilos que van apareciendo en un libro que se escribe por partes, para que cada celda diga el suyo aunque la hoja de
/// estilos se escriba al final.
/// </summary>
internal sealed class WorkbookStyles
{
    // Los números más bajos son los formatos propios de Excel.
    private const uint FirstCustomFormatId = 164;

    // El primero es el de una celda sin estilo.
    private readonly List<CellStyle> _styles = [default];
    private readonly Dictionary<CellStyle, uint> _indexes = new() { [default] = 0 };
    private readonly List<string> _formats = [];

    internal uint IndexOf(string? format = null, bool bold = false, bool quotePrefix = false, bool wrapText = false)
    {
        var style = new CellStyle(string.IsNullOrWhiteSpace(format) ? null : format, bold, quotePrefix, wrapText);
        if (_indexes.TryGetValue(style, out var index)) return index;
        index = (uint)_styles.Count;
        _styles.Add(style);
        _indexes[style] = index;
        if (style.Format is { } custom && !_formats.Contains(custom, StringComparer.Ordinal)) _formats.Add(custom);
        return index;
    }

    internal Stylesheet Build()
    {
        var sheet = new Stylesheet(
            new Fonts(ToFont(bold: false), ToFont(bold: true)),
            new Fills(ToFill(PatternValues.None), ToFill(PatternValues.Gray125)),
            new Borders(new Border()),
            new CellStyleFormats(new CellFormat()),
            new CellFormats(_styles.Select(ToCellFormat)));
        if (_formats.Count > 0)
            sheet.NumberingFormats = new NumberingFormats(_formats.Select(format =>
                new NumberingFormat { NumberFormatId = FormatId(format), FormatCode = format }));
        return sheet;
    }

    private CellFormat ToCellFormat(CellStyle style) => new()
    {
        NumberFormatId = style.Format is { } format ? FormatId(format) : 0,
        FontId = style.Bold ? 1u : 0u,
        FormatId = 0,
        QuotePrefix = style.QuotePrefix,
        ApplyNumberFormat = style.Format is not null,
        ApplyFont = style.Bold,
        ApplyAlignment = style.WrapText,
        Alignment = style.WrapText ? new Alignment { WrapText = true } : null,
    };

    private uint FormatId(string format) => FirstCustomFormatId + (uint)_formats.IndexOf(format);

    private static Font ToFont(bool bold)
    {
        var font = new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" });
        if (bold) font.Bold = new Bold();
        return font;
    }

    private static Fill ToFill(PatternValues pattern) => new(new PatternFill { PatternType = pattern });

    private readonly record struct CellStyle(string? Format, bool Bold, bool QuotePrefix, bool WrapText);
}

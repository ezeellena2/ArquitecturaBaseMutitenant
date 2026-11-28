using ClosedXML.Excel;

namespace ArquitecturaBaseMultitenant.Infrastructure.Spreadsheets;

/// <summary>
/// Escribe texto literal en celdas de Excel protegiendo contra inyección de fórmulas: los textos que empiezan con
/// <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tabulación o retorno llevan <c>IncludeQuotePrefix</c>, así al editarlos en
/// Excel o guardar la planilla como CSV siguen siendo texto y al reimportar conservan su valor original.
/// </summary>
internal static class SpreadsheetCellText
{
    public static void Write(IXLCell cell, string value)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(value);
        cell.SetValue(value);
        if (NeedsQuotePrefix(value)) cell.Style.IncludeQuotePrefix = true;
    }

    public static bool NeedsQuotePrefix(string value) =>
        value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r';
}

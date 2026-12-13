using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// La planilla de la descarga de un reporte (ADR 0074, pilar 2), como el Excel de la E15: los encabezados en la cultura de quien
/// descarga, el <c>.xlsx</c> con celdas tipadas y el <c>.csv</c> con los valores formateados por <see cref="DisplayFormatter"/>,
/// las fechas en la zona de la organización y el nombre <c>&lt;dataset&gt;-&lt;fecha&gt;</c>.
/// </summary>
internal sealed class AssistantReportSheetBuilder(IAssistantReportSpreadsheet sheets, DisplayFormatter formatter, ITenantSettingsReader settings,
    ITimeZoneService zones, TimeProvider clock)
{
    internal const string XlsxMediaType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    internal const string CsvMediaType = FileMediaTypes.Csv;
    // El nombre de una hoja de Excel: hasta 31 caracteres y sin []:*?/\.
    private const int SheetNameLength = 31;

    internal async Task<AssistantFileResponse> BuildAsync(ReportDatasetDefinition definition, ReportResult report, AssistantReportExportFormat format,
        CancellationToken ct)
    {
        var timeZoneId = (await settings.FindCurrentAsync(ct))?.DefaultTimeZoneId ?? TimeZoneInfo.Utc.Id;
        var headers = report.Columns.Select(column => column.Label ?? ReportTexts.Column(definition, column.Key, CultureInfo.CurrentUICulture)).ToArray();
        // Un enum, con su texto en la cultura de quien descarga («Clientes», no «Customers»).
        var rows = report.Rows.Select(row => row.Select((value, index) =>
            report.Columns[index].Type == ReportColumnType.Enum && value is string raw
                ? ReportTexts.Value(definition, report.Columns[index].Key, raw, CultureInfo.CurrentUICulture)
                : value).ToArray()).ToArray();
        var today = DateOnly.FromDateTime(zones.ConvertToLocal(clock.GetUtcNow().UtcDateTime, timeZoneId));
        var name = definition.Key + "-" + VersionWireFormatter.FormatIsoDate(today);
        if (format == AssistantReportExportFormat.Csv)
        {
            var culture = await formatter.CreateForCurrentCultureAsync(timeZoneId, ct);
            var text = rows.Select(row => (IReadOnlyList<string>)[.. row.Select((value, index) =>
                Text(value, culture, report.Columns[index].IsMonetary))]).ToArray();
            return new AssistantFileResponse(new MemoryStream(sheets.WriteCsv(headers, text)), CsvMediaType, name + ".csv");
        }
        var cells = rows.Select(row => (IReadOnlyList<AssistantReportCell>)[.. row.Select(value => Cell(value, timeZoneId))]).ToArray();
        var content = await sheets.WriteXlsxAsync(SheetName(ReportTexts.Name(definition, CultureInfo.CurrentUICulture), definition.Key), headers, cells, ct);
        return new AssistantFileResponse(new MemoryStream(content), XlsxMediaType, name + ".xlsx");
    }

    private AssistantReportCell Cell(object? value, string timeZoneId) => value switch
    {
        null => new AssistantReportCell(null),
        DateOnly day => new AssistantReportCell(null, Date: day),
        DateTime instant => new AssistantReportCell(null, LocalTimestamp: zones.ConvertToLocal(instant, timeZoneId)),
        bool flag => new AssistantReportCell(null, Boolean: flag),
        string text => new AssistantReportCell(text),
        _ when Number(value) is { } number => new AssistantReportCell(null, number),
        _ => new AssistantReportCell(Convert.ToString(value, CultureInfo.InvariantCulture)),
    };

    private string Text(object? value, DisplayFormatContext culture, bool isMonetary) => value switch
    {
        null => string.Empty,
        DateOnly day => formatter.FormatDate(day, culture),
        DateTime instant => formatter.FormatInstant(instant, culture),
        bool flag => formatter.FormatBoolean(flag, culture),
        string text => text,
        _ when Number(value) is { } number => formatter.FormatDecimal(number, isMonetary || number.Scale == 0 ? number.Scale : 2, culture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    private static decimal? Number(object value) => value switch
    {
        int number => number,
        long number => number,
        decimal number => number,
        _ => null,
    };

    private static string SheetName(string title, string fallback)
    {
        var safe = new string([.. title.Where(character => !char.IsControl(character) && !"[]:*?/\\".Contains(character, StringComparison.Ordinal))]).Trim();
        return safe.Length == 0 ? fallback : safe[..Math.Min(safe.Length, SheetNameLength)];
    }
}

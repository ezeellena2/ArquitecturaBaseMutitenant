using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// El nombre de un reporte guardado (ADR 0074, pilar 2): el del dataset y por qué columnas agrupa, en la cultura dada. Lo usan el GET
/// del reporte y el mensaje del historial y del SSE, para que la tarjeta diga su nombre también mientras carga o si falla la lectura.
/// Sin el dataset con esa versión no hay nombre.
/// </summary>
public sealed class AssistantReportTitleBuilder(ReportQueryPolicy datasets)
{
    /// <summary>Lo que el mensaje dice de su reporte: id, dataset, versión y nombre.</summary>
    public AssistantMessageReportResponse Summary(AssistantReportBase report, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new(report.Id, report.Dataset, report.DatasetVersion,
            datasets.Find(report.Dataset, report.DatasetVersion) is { } definition ? Title(definition, report, culture) : null);
    }

    internal static string Title(ReportDatasetDefinition definition, AssistantReportBase report, CultureInfo culture) => ReportTexts.Title(definition,
        [.. AssistantReportBuilder.Restore(report).GroupBy.Select(group => group.Dimension)], culture);
}

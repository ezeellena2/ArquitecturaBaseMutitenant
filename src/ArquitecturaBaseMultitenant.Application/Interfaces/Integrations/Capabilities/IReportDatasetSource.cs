using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>
/// Los datasets de reporte de un área (ADR 0074, pilar 2). Hay una por área, de sufijo <c>DatasetSource</c>; la definición es
/// un dato y la consulta base (<c>IQueryable</c> sin seguimiento, sobre el filtro EF y RLS de siempre) vive en Infrastructure,
/// junto a los readers del área. Nunca arma SQL en texto (ADR 0053).
/// </summary>
public interface IReportDatasetSource
{
    /// <summary>Los datasets del área, estáticos: no dependen de quién llama ni de la organización.</summary>
    IReadOnlyList<ReportDatasetDefinition> Datasets { get; }
}

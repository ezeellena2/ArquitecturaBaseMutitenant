using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Validation.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Capabilities;

/// <summary>
/// Decide si una consulta de reporte se puede correr (ADR 0074, pilar 2): busca su dataset con esa versión entre los registrados
/// y la valida con <see cref="ReportQueryValidator"/>. El rechazo es un <see cref="ValidationError"/> con el código
/// <c>Reports.Query.*</c> de la primera falla y, por campo de la consulta (<c>filters.0</c>), los códigos de cada una, para que el
/// modelo la corrija. No autoriza: eso lo hace <see cref="CapabilityInvoker"/> antes.
/// </summary>
public sealed class ReportQueryPolicy(IEnumerable<IReportDatasetSource> sources)
{
    private static readonly ReportQueryValidator Validator = new();

    /// <summary>Todos los datasets registrados, sin filtrar por quien pregunta: el canal filtra con <see cref="CapabilityInvoker"/>.</summary>
    public IReadOnlyList<ReportDatasetDefinition> All => [.. sources.SelectMany(source => source.Datasets)];

    /// <summary>La definición del dataset con esa clave y versión, o <c>null</c> si no está registrada.</summary>
    public ReportDatasetDefinition? Find(string? dataset, int version) => sources.SelectMany(source => source.Datasets)
        .FirstOrDefault(definition => definition.Key == dataset && definition.Version == version);

    /// <summary>La definición del dataset de <paramref name="query"/> si la consulta es válida contra ella.</summary>
    public Result<ReportDatasetDefinition> Check(ReportQuery query)
    {
        var catalog = CheckShape(query);
        return catalog.IsSuccess ? CheckResolved(query, catalog.Value) : catalog.Error;
    }

    /// <summary>Valida la forma y los topes antes de que una consulta resuelva campos que dependen de sus filtros.</summary>
    public Result<ReportDatasetDefinition> CheckShape(ReportQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (Find(query.Dataset, query.Version) is not { } definition) return ReportQueryErrors.UnknownDataset;
        // Un JSON con una lista nula o un elemento nulo es un pedido mal armado, no un bug.
        if (query.Filters is null || query.GroupBy is null || query.Metrics is null || query.Sort is null)
            return Whole(ReportQueryErrors.InvalidValueCode);

        // Una lista enorme se corta antes de recorrerla elemento por elemento.
        if (query.Filters.Count > ReportQueryLimits.MaxFilters || query.GroupBy.Count > ReportQueryLimits.MaxGroupBy
            || query.Metrics.Count > ReportQueryLimits.MaxMetrics || query.Sort.Count > ReportQueryLimits.MaxSort)
            return Whole(ReportQueryErrors.TooComplexCode);
        if (query.Filters.Any(item => item is null) || query.GroupBy.Any(item => item is null)
            || query.Metrics.Any(item => item is null) || query.Sort.Any(item => item is null))
            return Whole(ReportQueryErrors.InvalidValueCode);

        for (var index = 0; index < query.Metrics.Count; index++)
        {
            if (query.Metrics[index].Key is null)
                return Rejected(ReportQueryErrors.UnknownDimensionCode, new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    [$"metrics.{index}"] = [ReportQueryErrors.UnknownDimensionCode],
                });
        }

        return definition;
    }

    /// <summary>Valida cada campo contra la definición concreta, después de comprobar <see cref="CheckShape"/>.</summary>
    public static Result<ReportDatasetDefinition> CheckResolved(ReportQuery query, ReportDatasetDefinition definition)
    {
        var failures = Validator.Validate(new ReportQueryCheck(query, definition)).Errors;
        if (failures.Count == 0) return definition;
        return Rejected(failures[0].ErrorCode, failures
            .GroupBy(failure => RequestValidator.ToFieldName(failure.PropertyName), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(failure => failure.ErrorCode).Distinct(StringComparer.Ordinal).ToArray(),
                StringComparer.Ordinal));
    }

    private static ValidationError Whole(string code) =>
        Rejected(code, new Dictionary<string, string[]>(StringComparer.Ordinal) { ["query"] = [code] });

    private static ValidationError Rejected(string code, IReadOnlyDictionary<string, string[]> errors) =>
        new(code, "The report query is not valid for its dataset.", errors);
}

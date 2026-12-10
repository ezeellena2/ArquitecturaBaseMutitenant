using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Validation.Capabilities;

/// <summary>
/// Valida una consulta de reporte contra la definición de su dataset (ADR 0074, pilar 2): los topes de
/// <see cref="ReportQueryLimits"/>, que cada filtro, agrupación, métrica y orden exista y se pueda usar así, que cada valor se lea
/// con el tipo de su dimensión y que un monto se agrupe o filtre por su moneda. Cada falla lleva su código <c>Reports.Query.*</c>.
/// </summary>
internal sealed class ReportQueryValidator : AbstractValidator<ReportQueryCheck>
{
    private static readonly ReportMetricKind[] MoneyKinds = [ReportMetricKind.Sum, ReportMetricKind.Avg, ReportMetricKind.Min, ReportMetricKind.Max];

    public ReportQueryValidator()
    {
        RuleFor(check => check.Query.Filters.Count).LessThanOrEqualTo(ReportQueryLimits.MaxFilters).OverridePropertyName("filters")
            .WithErrorCode(ReportQueryErrors.TooComplexCode).WithMessage(_ => ValidationTexts.ReportTooComplex);
        RuleFor(check => check.Query.GroupBy.Count).LessThanOrEqualTo(ReportQueryLimits.MaxGroupBy).OverridePropertyName("groupBy")
            .WithErrorCode(ReportQueryErrors.TooComplexCode).WithMessage(_ => ValidationTexts.ReportTooComplex);
        RuleFor(check => check.Query.Metrics.Count).InclusiveBetween(1, ReportQueryLimits.MaxMetrics).OverridePropertyName("metrics")
            .WithErrorCode(ReportQueryErrors.TooComplexCode).WithMessage(_ => ValidationTexts.ReportTooComplex);
        RuleFor(check => check.Query.Sort.Count).LessThanOrEqualTo(ReportQueryLimits.MaxSort).OverridePropertyName("sort")
            .WithErrorCode(ReportQueryErrors.TooComplexCode).WithMessage(_ => ValidationTexts.ReportTooComplex);

        // Cada elemento tiene a lo sumo un problema, el primero de su lista: una regla por código, sin cortar los elementos siguientes.
        RuleForEach(check => check.Query.Filters)
            .Must((check, filter) => FilterProblem(check, filter) != ReportQueryErrors.UnknownDimensionCode)
            .WithErrorCode(ReportQueryErrors.UnknownDimensionCode).WithMessage(_ => ValidationTexts.ReportDimensionUnknown)
            .Must((check, filter) => FilterProblem(check, filter) != ReportQueryErrors.OperatorNotAllowedCode)
            .WithErrorCode(ReportQueryErrors.OperatorNotAllowedCode).WithMessage(_ => ValidationTexts.ReportOperatorNotAllowed)
            .Must((check, filter) => FilterProblem(check, filter) != ReportQueryErrors.TooComplexCode)
            .WithErrorCode(ReportQueryErrors.TooComplexCode).WithMessage(_ => ValidationTexts.ReportTooComplex)
            .Must((check, filter) => FilterProblem(check, filter) != ReportQueryErrors.InvalidValueCode)
            .WithErrorCode(ReportQueryErrors.InvalidValueCode).WithMessage(_ => ValidationTexts.ReportValueInvalid)
            .OverridePropertyName("filters");

        RuleForEach(check => check.Query.GroupBy)
            .Must((check, group) => GroupProblem(check, group) != ReportQueryErrors.UnknownDimensionCode)
            .WithErrorCode(ReportQueryErrors.UnknownDimensionCode).WithMessage(_ => ValidationTexts.ReportDimensionUnknown)
            .Must((check, group) => GroupProblem(check, group) != ReportQueryErrors.OperatorNotAllowedCode)
            .WithErrorCode(ReportQueryErrors.OperatorNotAllowedCode).WithMessage(_ => ValidationTexts.ReportOperatorNotAllowed)
            .Must((check, group) => GroupProblem(check, group) != ReportQueryErrors.InvalidValueCode)
            .WithErrorCode(ReportQueryErrors.InvalidValueCode).WithMessage(_ => ValidationTexts.ReportValueInvalid)
            .OverridePropertyName("groupBy");

        RuleForEach(check => check.Query.Metrics)
            .Must((check, metric) => MetricProblem(check, metric) != ReportQueryErrors.UnknownDimensionCode)
            .WithErrorCode(ReportQueryErrors.UnknownDimensionCode).WithMessage(_ => ValidationTexts.ReportDimensionUnknown)
            .Must((check, metric) => MetricProblem(check, metric) != ReportQueryErrors.InvalidValueCode)
            .WithErrorCode(ReportQueryErrors.InvalidValueCode).WithMessage(_ => ValidationTexts.ReportValueInvalid)
            .Must((check, metric) => MetricProblem(check, metric) != ReportQueryErrors.MixedCurrenciesCode)
            .WithErrorCode(ReportQueryErrors.MixedCurrenciesCode).WithMessage(_ => ValidationTexts.ReportMixedCurrencies)
            .OverridePropertyName("metrics");

        RuleForEach(check => check.Query.Sort)
            .Must((check, sort) => SortProblem(check, sort) != ReportQueryErrors.UnknownDimensionCode)
            .WithErrorCode(ReportQueryErrors.UnknownDimensionCode).WithMessage(_ => ValidationTexts.ReportDimensionUnknown)
            .Must((check, sort) => SortProblem(check, sort) != ReportQueryErrors.OperatorNotAllowedCode)
            .WithErrorCode(ReportQueryErrors.OperatorNotAllowedCode).WithMessage(_ => ValidationTexts.ReportOperatorNotAllowed)
            .Must((check, sort) => SortProblem(check, sort) != ReportQueryErrors.InvalidValueCode)
            .WithErrorCode(ReportQueryErrors.InvalidValueCode).WithMessage(_ => ValidationTexts.ReportValueInvalid)
            .OverridePropertyName("sort");
    }

    private static string? FilterProblem(ReportQueryCheck check, ReportFilter filter)
    {
        if (Dimension(check, filter.Dimension) is not { } dimension) return ReportQueryErrors.UnknownDimensionCode;
        if (!dimension.FilterOperators.Contains(filter.Op) || !ReportFilterValue.Fits(dimension.Type, filter.Op))
            return ReportQueryErrors.OperatorNotAllowedCode;
        if (filter.Values is { Count: > ReportQueryLimits.MaxFilterValues }) return ReportQueryErrors.TooComplexCode;
        return ValidValues(dimension.Type, filter) ? null : ReportQueryErrors.InvalidValueCode;
    }

    // Una fecha se agrupa siempre por un tramo, y solo una fecha; cada dimensión, una vez.
    private static string? GroupProblem(ReportQueryCheck check, ReportGrouping group)
    {
        if (Dimension(check, group.Dimension) is not { } dimension) return ReportQueryErrors.UnknownDimensionCode;
        if (!dimension.Groupable) return ReportQueryErrors.OperatorNotAllowedCode;
        return ReportFilterValue.IsDate(dimension.Type) == (group.Bucket is not null)
            && (group.Bucket is null || Enum.IsDefined(group.Bucket.Value))
            && check.Query.GroupBy.Count(other => other.Dimension == group.Dimension) == 1 ? null : ReportQueryErrors.InvalidValueCode;
    }

    private static string? MetricProblem(ReportQueryCheck check, ReportMetricSelection selection)
    {
        if (Metric(check, selection.Key) is not { } metric) return ReportQueryErrors.UnknownDimensionCode;
        if (check.Query.Metrics.Count(other => other.Key == selection.Key) != 1) return ReportQueryErrors.InvalidValueCode;
        return SingleCurrency(check, metric) ? null : ReportQueryErrors.MixedCurrenciesCode;
    }

    // Se ordena por una dimensión agrupada o una métrica pedida, cada una una vez.
    private static string? SortProblem(ReportQueryCheck check, ReportSort sort)
    {
        var dimension = Dimension(check, sort.Key);
        if (dimension is null && Metric(check, sort.Key) is null) return ReportQueryErrors.UnknownDimensionCode;
        if (dimension is { Sortable: false }) return ReportQueryErrors.OperatorNotAllowedCode;
        return (check.Query.GroupBy.Any(group => group.Dimension == sort.Key) || check.Query.Metrics.Any(metric => metric.Key == sort.Key))
            && check.Query.Sort.Count(other => other.Key == sort.Key) == 1 ? null : ReportQueryErrors.InvalidValueCode;
    }

    private static ReportDimension? Dimension(ReportQueryCheck check, string? key) =>
        check.Dataset.Dimensions.FirstOrDefault(dimension => dimension.Key == key);

    private static ReportMetric? Metric(ReportQueryCheck check, string? key) =>
        check.Dataset.Metrics.FirstOrDefault(metric => metric.Key == key);

    // La forma del filtro según su operador, y cada valor leído con el tipo de la dimensión.
    private static bool ValidValues(ReportDimensionType type, ReportFilter filter) => filter.Op switch
    {
        ReportFilterOperator.In => filter is { Value: null, From: null, To: null, Values.Count: > 0 }
            && filter.Values.All(value => ReportFilterValue.Read(type, value) is not null),
        ReportFilterOperator.Between => filter is { Value: null, Values: null } && RangeIsOrdered(type, filter.From, filter.To),
        _ => filter is { Values: null, From: null, To: null } && ReportFilterValue.Read(type, filter.Value) is not null,
    };

    private static bool RangeIsOrdered(ReportDimensionType type, string? from, string? to) =>
        (ReportFilterValue.Read(type, from), ReportFilterValue.Read(type, to)) switch
        {
            (DateOnly start, DateOnly end) => start <= end,
            (decimal floor, decimal ceiling) => floor <= ceiling,
            _ => false,
        };

    // Un sum, avg, min o max de un monto exige una sola moneda por fila: agrupar por ella o filtrarla con un único valor.
    private static bool SingleCurrency(ReportQueryCheck check, ReportMetric metric) =>
        metric.Money is not { } currency || !MoneyKinds.Contains(metric.Kind)
        || check.Query.GroupBy.Any(group => group.Dimension == currency)
        || check.Query.Filters.Any(filter => filter.Dimension == currency
            && (filter.Op == ReportFilterOperator.Eq || filter is { Op: ReportFilterOperator.In, Values.Count: 1 }));
}

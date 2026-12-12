using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Dimensiones y métricas decididas contra las versiones publicadas y los campos sellados del formulario.</summary>
internal static class FormSubmissionReportFields
{
    internal const string FieldPrefix = "field:";
    internal const string CurrencyPrefix = "currency:";
    private const string GuidPattern = "[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}";
    private static readonly string FieldPattern = FieldPrefix + GuidPattern
        + $"(?::[a-z][a-z0-9_]{{0,{FormCatalogValueText.Number(FormsTextLimits.FieldKey - 1)}}})?";

    internal static readonly ReportDynamicFields Pattern = new(
        "^(?:" + FieldPattern + "|" + CurrencyPrefix + FieldPrefix + GuidPattern + ")$",
        "^(?:sum|avg|min|max):" + FieldPattern + "$");

    private static readonly ReportFilterOperator[] NumberOperators =
        [ReportFilterOperator.Eq, ReportFilterOperator.Gte, ReportFilterOperator.Lte, ReportFilterOperator.Between];
    private static readonly ReportFilterOperator[] DateOperators =
        [ReportFilterOperator.Between, ReportFilterOperator.Gte, ReportFilterOperator.Lte];

    internal static Field[] Requested(FormRecordSchema schema, ReportQuery query)
    {
        var keys = query.Filters.Select(filter => filter.Dimension)
            .Concat(query.GroupBy.Select(group => group.Dimension))
            .Concat(query.Metrics.Select(metric => MetricField(metric.Key)))
            .ToHashSet(StringComparer.Ordinal);
        return [.. AllFields(schema).Where(field => keys.Contains(field.Key) || (field.Money && keys.Contains(field.CurrencyKey)))];
    }

    internal static ReportDatasetDefinition Describe(ReportDatasetDefinition definition, IReadOnlyList<Field> fields) =>
        definition with
        {
            Dimensions = [.. definition.Dimensions, .. fields.SelectMany(Dimensions)],
            Metrics = [.. definition.Metrics, .. fields.Where(field => field.Measurable).SelectMany(Metrics)],
        };

    private static IEnumerable<ReportDimension> Dimensions(Field field)
    {
        yield return new ReportDimension(field.Key, field.Type, Operators(field), field.Groupable, field.Groupable);
        if (field.Money) yield return ReportDimension.Choice(field.CurrencyKey, ReportDimensionType.Currency);
    }

    private static ReportFilterOperator[] Operators(Field field) => field.Type switch
    {
        ReportDimensionType.Number => NumberOperators,
        ReportDimensionType.CivilDate => DateOperators,
        ReportDimensionType.Text when field.Kind == FieldKind.CatalogChoice => [ReportFilterOperator.In],
        ReportDimensionType.Text => [ReportFilterOperator.Contains],
        ReportDimensionType.Bool when field.Kind is FieldKind.Files or FieldKind.Location => [ReportFilterOperator.Eq],
        _ => [ReportFilterOperator.In],
    };

    internal static IEnumerable<ReportMetric> Metrics(Field field)
    {
        var money = field.Money ? field.CurrencyKey : null;
        yield return new ReportMetric($"sum:{field.Key}", ReportMetricKind.Sum, field.MetricColumn, money);
        yield return new ReportMetric($"avg:{field.Key}", ReportMetricKind.Avg, field.MetricColumn, money);
        yield return new ReportMetric($"min:{field.Key}", ReportMetricKind.Min, field.MetricColumn, money);
        yield return new ReportMetric($"max:{field.Key}", ReportMetricKind.Max, field.MetricColumn, money);
    }

    private static string MetricField(string key)
    {
        var separator = key.IndexOf(':', StringComparison.Ordinal);
        return separator < 0 ? key : key[(separator + 1)..];
    }

    private static IEnumerable<Field> AllFields(FormRecordSchema schema)
    {
        foreach (var question in schema.Questions)
        {
            if (Question(question) is { } field) yield return field;
            foreach (var subcolumn in question.Subcolumns)
            {
                if (CatalogField(question, subcolumn) is { } sealedField) yield return sealedField;
            }
        }
    }

    private static Field? Question(FormRecordSchemaQuestion question) => question.Type switch
    {
        FormQuestionType.Choice or FormQuestionType.MultiChoice => new(question, null, FieldKind.Choice, ReportDimensionType.Uuid),
        FormQuestionType.ShortText or FormQuestionType.LongText or FormQuestionType.Email => new(question, null, FieldKind.Text, ReportDimensionType.Text),
        FormQuestionType.Number or FormQuestionType.Calculation or FormQuestionType.Rows =>
            new(question, null, FieldKind.Number, ReportDimensionType.Number),
        FormQuestionType.YesNo => new(question, null, FieldKind.YesNo, ReportDimensionType.Bool),
        FormQuestionType.Date => new(question, null, FieldKind.Date, ReportDimensionType.CivilDate),
        FormQuestionType.Photo or FormQuestionType.Document => new(question, null, FieldKind.Files, ReportDimensionType.Bool),
        FormQuestionType.Location => new(question, null, FieldKind.Location, ReportDimensionType.Bool),
        _ => null,
    };

    private static Field? CatalogField(FormRecordSchemaQuestion question, FormRecordSchemaSubcolumn column) =>
        question.RowsOf is not null ? null : column.Type switch
        {
            FormCatalogFieldType.Text => new(question, column, FieldKind.Text, ReportDimensionType.Text),
            FormCatalogFieldType.Date => new(question, column, FieldKind.Date, ReportDimensionType.CivilDate),
            FormCatalogFieldType.YesNo => new(question, column, FieldKind.YesNo, ReportDimensionType.Bool),
            FormCatalogFieldType.Catalog => new(question, column, FieldKind.CatalogChoice, ReportDimensionType.Text),
            FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber =>
                new(question, column, FieldKind.Number, ReportDimensionType.Number),
            _ => null,
        };

    internal sealed record Field(FormRecordSchemaQuestion Question, FormRecordSchemaSubcolumn? Subcolumn, FieldKind Kind, ReportDimensionType Type)
    {
        internal string Key => Subcolumn?.ColumnKey ?? Question.ColumnKey;
        internal string Label => Subcolumn?.Label ?? Question.Label;
        internal string CurrencyKey => CurrencyPrefix + Key;
        internal string MetricColumn => Kind == FieldKind.Files ? $"files:{Key}" : Key;
        internal bool Expands => Question.Type == FormQuestionType.MultiChoice && (Kind != FieldKind.Text || Subcolumn is not null);
        internal bool Groupable => Question.RowsOf is null
            && Kind != FieldKind.Text
            && (Kind != FieldKind.Number || Expands);
        internal bool Measurable => Question.RowsOf is null && !Expands && Kind is FieldKind.Number or FieldKind.Files;
        internal bool Money => Subcolumn is null && Question.RowsOf is null && Question.Currency is not null;
    }

    internal enum FieldKind { Choice, CatalogChoice, Number, YesNo, Date, Text, Files, Location }
}

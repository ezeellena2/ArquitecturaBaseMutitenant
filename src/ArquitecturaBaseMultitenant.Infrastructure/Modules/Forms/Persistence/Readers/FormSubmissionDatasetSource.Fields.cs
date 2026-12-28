using System.Globalization;
using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using static ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers.FormSubmissionReportFields;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Campos dinámicos, condiciones y agrupaciones del dataset de respuestas de formularios.</summary>
internal sealed partial class FormSubmissionDatasetSource
{
    private static FormRecordConditionInput?[] PlanConditions(IReadOnlyList<ReportFilter> filters,
        Dictionary<string, FormSubmissionReportFields.Field> fields, HashSet<string> applied)
    {
        var conditions = new List<FormRecordConditionInput?>();
        foreach (var filter in filters)
        {
            if (!fields.TryGetValue(filter.Dimension, out var field) || field.Subcolumn is not null
                || field.Kind is FieldKind.Files or FieldKind.Location || field.Question.Type == FormQuestionType.Rows)
                continue;

            var question = field.Question;
            if (filter.Op == ReportFilterOperator.Between)
            {
                conditions.Add(new(question.FieldId, FormConditionOperators.GreaterOrEqual, [filter.From!]));
                conditions.Add(new(question.FieldId, FormConditionOperators.LessOrEqual, [filter.To!]));
            }
            else
            {
                var op = filter.Op switch
                {
                    ReportFilterOperator.Eq => FormConditionOperators.EqualTo,
                    ReportFilterOperator.Gte => FormConditionOperators.GreaterOrEqual,
                    ReportFilterOperator.Lte => FormConditionOperators.LessOrEqual,
                    ReportFilterOperator.Contains => FormConditionOperators.Contains,
                    ReportFilterOperator.In when question.Type == FormQuestionType.MultiChoice => FormConditionOperators.AnyOf,
                    ReportFilterOperator.In => FormConditionOperators.In,
                    _ => throw new InvalidOperationException("The validated report operator cannot filter a form question."),
                };
                conditions.Add(new(question.FieldId, op, Selection(filter)));
            }
            applied.Add(filter.Dimension);
        }
        return [.. conditions];
    }

    private LambdaExpression AnswerField(FormSubmissionReportFields.Field field, IQueryable<FormRecordValue> values)
    {
        var first = values.Where(value => value.Position == 0);
        var fieldId = field.Question.FieldId;
        var fileRows = FormRecordQueryFilters.Files(context, tenantContext.RequiredTenantId).Where(file => file.FieldId == fieldId);
        return field.Kind switch
        {
            FieldKind.Choice => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.ChoiceId).FirstOrDefault()),
            FieldKind.Number => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.NumberValue).FirstOrDefault()),
            FieldKind.Date => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.DateValue).FirstOrDefault()),
            FieldKind.YesNo => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.BoolValue).FirstOrDefault()),
            FieldKind.Text => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.TextValue).FirstOrDefault()),
            FieldKind.Files => Field(row => fileRows.Any(file => file.RecordId == row.Record.Id)),
            FieldKind.Location => Field(row => first.Any(value => value.RecordId == row.Record.Id)),
            _ => throw new InvalidOperationException("Unknown form report field."),
        };
    }

    private static LambdaExpression SealedField(FormSubmissionReportFields.Field field,
        IQueryable<FormRecordQueryFilters.FormRecordSealedKeyRow> values)
    {
        var first = values.Where(value => value.Position == 0);
        return field.Kind switch
        {
            FieldKind.Number => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.Number).FirstOrDefault()),
            FieldKind.Date => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.Date).FirstOrDefault()),
            FieldKind.YesNo => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.Bool).FirstOrDefault()),
            _ => Field(row => first.Where(value => value.RecordId == row.Record.Id).Select(value => value.Text).FirstOrDefault()),
        };
    }

    private IQueryable<FormRecordQueryFilters.FormRecordSealedKeyRow> SealedKeys(Guid tenantId, FormSubmissionReportFields.Field field,
        FormRecordSchemaSubcolumn column) => FormRecordQueryFilters.SealedKeys(context, tenantId, field.Question.FieldId, column.CatalogFieldId);

    private static IQueryable<FormRecordQueryFilters.FormRecordSealedKeyRow>? FilterSealedValues(ReportPlan plan, ReportFilter filter,
        FormSubmissionReportFields.Field field, IQueryable<FormRecordQueryFilters.FormRecordSealedKeyRow> values)
    {
        static LambdaExpression Value<T>(Expression<Func<FormRecordQueryFilters.FormRecordSealedKeyRow, T>> expression) => expression;
        var scalar = field.Kind switch
        {
            FieldKind.Number => Value(row => row.Number),
            FieldKind.Date => Value(row => row.Date),
            FieldKind.YesNo => Value(row => row.Bool),
            _ => Value(row => row.Text),
        };
        return SemanticReportExecutor.Filter(values, scalar, field.Type, filter, plan);
    }

    private void AddGroupingFields(ReportPlan plan, Dictionary<string, FormSubmissionReportFields.Field> byKey,
        Dictionary<string, LambdaExpression> definitions, List<IQueryable<GroupValue>> expansions, Guid tenantId)
    {
        foreach (var grouping in plan.Query.GroupBy)
        {
            var slot = expansions.Count;
            if (grouping.Dimension == CompanyKey)
            {
                expansions.Add(CompanyGroups(plan.PermittedCompanyIds));
                definitions[CompanyKey] = GroupField(slot, ReportDimensionType.Uuid);
            }
            else if (byKey.TryGetValue(grouping.Dimension, out var field) && field.Expands)
            {
                expansions.Add(field.Subcolumn is { } column
                    ? SealedGroups(field.Kind, SealedKeys(tenantId, field, column))
                    : ChoiceGroups(tenantId, field.Question.FieldId));
                definitions[field.Key] = GroupField(slot, field.Type);
            }
        }
    }

    private IQueryable<GroupValue> CompanyGroups(IReadOnlySet<Guid>? permittedCompanies)
    {
        var query = from record in TenantRecords()
                    from company in record.RespondentCompanyIds
                    select new GroupValue { RecordId = record.Id, Id = company, Text = null, Number = null, Date = null, Bool = null };
        if (permittedCompanies is null) return query;
        var ids = permittedCompanies.ToArray();
        return query.Where(group => group.Id != null && ids.Contains(group.Id.Value));
    }

    private IQueryable<GroupValue> ChoiceGroups(Guid tenantId, Guid fieldId) => FormRecordQueryFilters.Values(context, tenantId)
        .Where(value => value.FieldId == fieldId && value.ChoiceId != null)
        .Select(value => new GroupValue { RecordId = value.RecordId, Id = value.ChoiceId, Text = null, Number = null, Date = null, Bool = null })
        .Distinct();

    private static IQueryable<GroupValue> SealedGroups(FieldKind kind, IQueryable<FormRecordQueryFilters.FormRecordSealedKeyRow> values) =>
        values.Select(value => new GroupValue
        {
            RecordId = value.RecordId,
            Id = null,
            Text = kind == FieldKind.CatalogChoice ? value.Text : null,
            Number = kind == FieldKind.Number ? value.Number : null,
            Date = kind == FieldKind.Date ? value.Date : null,
            Bool = kind == FieldKind.YesNo ? value.Bool : null,
        }).Distinct();

    private static IQueryable<Row> Expand(IQueryable<Row> rows, List<IQueryable<GroupValue>> expansions)
    {
        for (var slot = 0; slot < expansions.Count; slot++)
        {
            var matches = from row in rows
                          join value in expansions[slot] on row.Record.Id equals value.RecordId into expanded
                          from value in expanded.DefaultIfEmpty()
                          select new { row, value };
            rows = slot switch
            {
                0 => matches.Select(match => new Row { Record = match.row.Record, First = match.value, Second = match.row.Second, Third = match.row.Third }),
                1 => matches.Select(match => new Row { Record = match.row.Record, First = match.row.First, Second = match.value, Third = match.row.Third }),
                _ => matches.Select(match => new Row { Record = match.row.Record, First = match.row.First, Second = match.row.Second, Third = match.value }),
            };
        }
        return rows;
    }

    private static LambdaExpression GroupField(int slot, ReportDimensionType type)
    {
        var row = Expression.Parameter(typeof(Row), "row");
        var group = Expression.Property(row, slot switch { 0 => nameof(Row.First), 1 => nameof(Row.Second), _ => nameof(Row.Third) });
        var member = type switch
        {
            ReportDimensionType.Uuid => nameof(GroupValue.Id),
            ReportDimensionType.Number => nameof(GroupValue.Number),
            ReportDimensionType.CivilDate => nameof(GroupValue.Date),
            ReportDimensionType.Bool => nameof(GroupValue.Bool),
            _ => nameof(GroupValue.Text),
        };
        return Expression.Lambda(Expression.Property(group, member), row);
    }

    private static Dictionary<string, string> Labels(IReadOnlyList<FormSubmissionReportFields.Field> fields)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            labels[field.Key] = field.Label;
            if (field.Money) labels[field.CurrencyKey] = $"{field.Label} · {MetricLabel("Currency")}";
            foreach (var metric in Metrics(field))
                labels[metric.Key] = $"{field.Label} · {MetricLabel($"Metric.{metric.Kind}")}";
        }
        return labels;
    }

    private static string? MetricLabel(string key) => FormsTexts.ResourceManager.GetString($"Report.form_submissions@1.{key}",
        CultureInfo.CurrentUICulture);
}

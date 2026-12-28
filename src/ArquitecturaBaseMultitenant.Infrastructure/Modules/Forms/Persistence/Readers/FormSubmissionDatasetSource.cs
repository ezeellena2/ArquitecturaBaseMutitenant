using System.Globalization;
using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers.FormSubmissionReportFields;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Una respuesta por fila, con las mismas versiones y condiciones que la planilla cuando se pide un formulario.</summary>
internal sealed partial class FormSubmissionDatasetSource(
    ApplicationDbContext context,
    ITenantContext tenantContext,
    IFormSubmissionReportPolicy forms,
    IUserDisplayNameReader accounts,
    IStructuredContactSource contacts) : ReportDatasetQuery<FormSubmissionDatasetSource.Row>, IReportDatasetSource
{
    internal const string FormKey = "form";
    internal const string CompanyKey = "company";
    internal const string RespondentKey = "respondent";
    private const string ReceivedKey = "received";
    private const string IsCustomerKey = "isCustomer";
    private const string ChannelKey = FormRecordFacetKeys.Channel;
    private const string ItemsKey = "items";

    internal static readonly ReportDatasetDefinition Submissions = new()
    {
        Key = "form_submissions",
        Version = 1,
        Access = Access.Business,
        Module = "forms",
        Permissions = [Permissions.Forms.RecordsRead],
        ExportPermission = Permissions.Forms.RecordsExport,
        Exposure = CapabilityExposure.Organization,
        Routes = ["GET api/organization/forms/{id}/records/columns"],
        Screen = "business.forms",
        CompanyDimension = CompanyKey,
        SubjectDimension = RespondentKey,
        DynamicFields = Pattern,
        CanonicalNumericValues = true,
        Dimensions =
        [
            IdDimension(FormKey),
            ReportDimension.Instant(ReceivedKey),
            IdDimension(CompanyKey),
            IdDimension(RespondentKey),
            ReportDimension.YesNo(IsCustomerKey),
            ReportDimension.Choice(ChannelKey, ReportDimensionType.Enum),
        ],
        Metrics =
        [
            new("count", ReportMetricKind.Count),
            new("respondents", ReportMetricKind.CountDistinct, Of: RespondentKey),
            new(ItemsKey, ReportMetricKind.Sum, Of: ItemsKey),
        ],
        Texts = FormsTexts.ResourceManager,
    };

    private ResolvedReport? _resolved;
    internal static readonly ReportDatasetDefinition WithState = Submissions with
    {
        Version = 2,
        Dimensions = [.. Submissions.Dimensions, ReportDimension.Choice("state", ReportDimensionType.Enum)],
    };

    public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Submissions, WithState];
    public override string DatasetId => Submissions.Id;

    protected override IReadOnlyDictionary<string, LambdaExpression> Fields =>
        new Dictionary<string, LambdaExpression>(StringComparer.Ordinal)
        {
            [FormKey] = Field(row => row.Record.DefinitionId),
            [CompanyKey] = Field(row => row.First.Id),
            [RespondentKey] = Field(row => row.Record.RespondentUserId ?? row.Record.RespondentContactId),
            [ReceivedKey] = Field(row => row.Record.SubmittedAtUtc),
            [IsCustomerKey] = Field(row => row.Record.RespondentKind == FormRespondentKind.Contact),
            [ChannelKey] = Field(row => row.Record.Channel),
            ["state"] = Field(row => row.Record.State),
        };

    protected override IQueryable<Row> Query() => RowsOf(TenantRecords());

    protected override async Task<Result<ReportDatasetDefinition>> ResolveAsync(ReportDatasetDefinition definition, ReportQuery query,
        CancellationToken ct)
    {
        _resolved = null;
        _namedRecords = null;
        var formId = ExactFormId(query);
        if (formId is not { } id) return definition;

        var schema = await forms.LoadAsync(id, ct);
        if (schema.IsFailure) return schema.Error;
        var fields = Requested(schema.Value, query);
        _resolved = new ResolvedReport(query, schema.Value, fields);
        return Describe(definition, fields);
    }

    protected override async Task<Result<ReportQuerySource<Row>>> PrepareAsync(ReportPlan plan, CancellationToken ct)
    {
        var current = _resolved is { } resolved && ReferenceEquals(resolved.Query, plan.Query) ? resolved : null;
        var dynamicFields = current?.Fields ?? [];
        var byKey = dynamicFields.ToDictionary(field => field.Key, StringComparer.Ordinal);
        var applied = new HashSet<string>(StringComparer.Ordinal);
        var tenantId = tenantContext.RequiredTenantId;
        var formIds = plan.Query.Filters.Where(filter => filter.Dimension == FormKey)
            .SelectMany(Selection).Select(ParseId).Distinct().ToArray();
        if (formIds.Length > 0 && (current is null || formIds.Length > 1)
            && await PublishedFormsAsync(tenantId, formIds, ct) != formIds.Length)
            return FormDefinitionErrors.NotFound;

        var records = TenantRecords();
        var values = FormRecordQueryFilters.Values(context, tenantId);

        if (current is not null)
        {
            var conditions = PlanConditions(plan.Query.Filters, byKey, applied);
            var chosen = await forms.DecideAsync(current.Schema, conditions, ct);
            if (chosen.IsFailure) return chosen.Error;
            records = FormRecordQueryFilters.Filter(context, tenantId, chosen.Value);
        }

        if (plan.Dataset.Version == 2) records = records.Where(record => record.SupersededAtUtc == null);
        var filtered = ApplyPlanFilters(plan, records, tenantId, byKey, applied);
        if (filtered.IsFailure) return filtered.Error;
        records = filtered.Value;

        var definitions = new Dictionary<string, LambdaExpression>(Fields, StringComparer.Ordinal)
        {
            [ItemsKey] = Field(row => values.Where(value => value.RecordId == row.Record.Id && value.Type == FormQuestionType.Rows)
                .Sum(value => value.NumberValue)),
        };
        var expansions = new List<IQueryable<GroupValue>>(plan.Query.GroupBy.Count);
        AddGroupingFields(plan, byKey, definitions, expansions, tenantId);
        foreach (var field in dynamicFields)
        {
            var questionValues = values.Where(value => value.FieldId == field.Question.FieldId);
            var scalar = field.Subcolumn is { } column ? SealedField(field, SealedKeys(tenantId, field, column)) : AnswerField(field, questionValues);
            definitions.TryAdd(field.Key, scalar);
            if (field.Money) definitions[field.CurrencyKey] = Field(row => questionValues
                .Where(value => value.RecordId == row.Record.Id && value.Position == 0).Select(value => value.Currency).FirstOrDefault());
            if (field.Kind == FieldKind.Files)
            {
                var fileFieldId = field.Question.FieldId;
                var files = FormRecordQueryFilters.Files(context, tenantId).Where(file => file.FieldId == fileFieldId);
                definitions[field.MetricColumn] = Field(row => files.Count(file => file.RecordId == row.Record.Id));
            }
        }

        return new ReportQuerySource<Row>(RowsOf(records), definitions, applied,
            expansions.Count == 0 ? null : grouped => Expand(grouped, expansions),
            plan.Named ? Labels(dynamicFields) : null);
    }

    private IQueryable<FormRecord> TenantRecords()
    {
        var tenantId = tenantContext.RequiredTenantId;
        var forms = VisibleForms(tenantId);
        return context.Set<FormRecord>().AsNoTracking().Where(record => record.TenantId == tenantId
            && forms.Any(form => form.Id == record.DefinitionId));
    }

    private IQueryable<FormDefinition> VisibleForms(Guid tenantId) =>
        context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId);

    private Result<IQueryable<FormRecord>> ApplyPlanFilters(ReportPlan plan, IQueryable<FormRecord> records, Guid tenantId,
        Dictionary<string, FormSubmissionReportFields.Field> byKey, HashSet<string> applied)
    {
        if (plan.PermittedCompanyIds is { } permittedCompanies)
        {
            records = FormRecordQueryFilters.ByCompanyIds(records, [.. permittedCompanies]);
            applied.Add(CompanyKey);
        }

        foreach (var filter in plan.Query.Filters)
        {
            if (filter.Dimension == CompanyKey)
            {
                records = FormRecordQueryFilters.ByCompanyIds(records, Selection(filter).Select(ParseId).ToArray());
                applied.Add(CompanyKey);
            }
            else if (filter.Dimension == ChannelKey && Selection(filter).Any(channel => !FormRecord.Channels.Contains(channel)))
            {
                return InvalidFilter();
            }
            else if (byKey.TryGetValue(filter.Dimension, out var field) && field.Subcolumn is { } column && field.Expands)
            {
                var matched = FilterSealedValues(plan, filter, field, SealedKeys(tenantId, field, column));
                if (matched is null) return InvalidFilter();
                records = records.Where(record => matched.Any(value => value.RecordId == record.Id));
                applied.Add(filter.Dimension);
            }
        }

        return Result.Success(records);
    }

    private Task<int> PublishedFormsAsync(Guid tenantId, Guid[] ids, CancellationToken ct) =>
        VisibleForms(tenantId).CountAsync(form => ids.Contains(form.Id)
            && context.Set<FormDefinitionState>().Any(state => state.TenantId == tenantId
                && state.DefinitionId == form.Id && state.ActiveVersionId != null), ct);

    private static IQueryable<Row> RowsOf(IQueryable<FormRecord> records) => records.Select(record => new Row
    {
        Record = record,
        First = null!,
        Second = null!,
        Third = null!,
    });

    private static ReportDimension IdDimension(string key) =>
        new(key, ReportDimensionType.Uuid, [ReportFilterOperator.Eq, ReportFilterOperator.In], Groupable: true, Sortable: true);

    private static Guid? ExactFormId(ReportQuery query)
    {
        var exact = query.Filters.Where(filter => filter.Dimension == FormKey && filter.Op == ReportFilterOperator.Eq).ToArray();
        if (exact.Length == 0 || !FormConditionOperators.TryParseId(exact[0].Value, out var first)) return null;
        return exact.All(filter => FormConditionOperators.TryParseId(filter.Value, out var id) && first == id) ? first : null;
    }

    private static IReadOnlyList<string> Selection(ReportFilter filter) =>
        filter.Op == ReportFilterOperator.In ? filter.Values! : [filter.Value!];

    private static Guid ParseId(string raw) => Guid.Parse(raw, CultureInfo.InvariantCulture);

    private static ValidationError InvalidFilter() => new(ReportQueryErrors.InvalidValueCode,
        "The report query is not valid for its dataset.",
        new Dictionary<string, string[]>(StringComparer.Ordinal) { ["filters"] = [ReportQueryErrors.InvalidValueCode] });

    private sealed record ResolvedReport(ReportQuery Query, FormRecordSchema Schema, FormSubmissionReportFields.Field[] Fields);

    internal sealed class Row
    {
        public required FormRecord Record { get; init; }
        public required GroupValue First { get; init; }
        public required GroupValue Second { get; init; }
        public required GroupValue Third { get; init; }
    }

    internal sealed class GroupValue
    {
        public Guid RecordId { get; init; }
        public Guid? Id { get; init; }
        public string? Text { get; init; }
        public decimal? Number { get; init; }
        public DateOnly? Date { get; init; }
        public bool? Bool { get; init; }
    }
}

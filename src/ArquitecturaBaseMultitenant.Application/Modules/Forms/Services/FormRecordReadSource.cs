using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Lecturas de las respuestas y su versión sellada, por el mismo servicio de la planilla.</summary>
internal sealed class FormRecordReadSource(IFormDefinitionService definitions, IFormRecordQueryService records) : IReadCapabilitySource
{
    internal const string Overview = "org_form_records_overview";
    internal const string Columns = "org_form_record_columns";
    internal const string Search = "org_form_record_search";
    internal const string Get = "org_form_record";

    private static readonly CapabilityParameter FormId = new("formId", "uuid", true);
    internal static string[] VisibleStates => [.. Enum.GetNames<FormRecordState>().Where(name => name != nameof(FormRecordState.Superseded))];

    private static readonly CapabilityParameter RecordFilters = CapabilityParameter.WithFields("filters",
    [
        new("search", "string") { TextLimit = PagedRequest.MaxSearchLength },
        CapabilityParameter.Array("companies", new("company", "string", true), FormLimits.MaxRecordFilterValues),
        CapabilityParameter.Array("respondents", CapabilityParameter.WithFields("respondent",
            [new("kind", "string", true, Enum.GetNames<FormRespondentKind>()), new("id", "uuid", true)]), FormLimits.MaxRecordFilterValues),
        CapabilityParameter.Array("versions", new("version", "integer") { IntegerLimit = int.MaxValue }, FormLimits.MaxRecordFilterValues),
        CapabilityParameter.Array("channel", new("channel", "string", Values: [.. FormRecord.Channels]), FormRecord.Channels.Count),
        CapabilityParameter.WithFields("received",
            [new("preset", "string", Values: Enum.GetNames<FormRecordReceivedPreset>()), new("fromUtc", "utc"), new("toUtc", "utc")]),
        CapabilityParameter.Array("conditions", CapabilityParameter.WithFields("condition",
        [
            new("fieldId", "uuid", true),
            new("operator", "string", true, [.. Enum.GetValues<FormQuestionType>().SelectMany(FormRecordCondition.OperatorsOf)
                .Distinct(StringComparer.Ordinal)]),
            CapabilityParameter.Array("values", new("value", "string") { TextLimit = FormsTextLimits.RecordTextValue }, FormLimits.MaxRecordFilterValues),
        ]), FormLimits.MaxRecordFilterConditions),
    ]);

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        Define(Overview, [CapabilityParameter.Page, CapabilityParameter.PageSize, new("search", "string"),
            new("status", "string", Values: Enum.GetNames<FormOverviewStatusFilter>())],
            ["GET api/organization/forms/overview"], "business.forms"),
        Define(Columns, [FormId],
            ["GET api/organization/forms/{id}/records/columns"], "business.forms.records"),
        Define(Search, [FormId, CapabilityParameter.Page, CapabilityParameter.PageSize, new("search", "string"),
            new("submittedFromUtc", "utc"), new("submittedToUtc", "utc"), RecordFilters,
            new("sort", "string", Values: [.. SearchFormRecordsRequest.SortableFields.SelectMany(field => new[] { field, "-" + field })]),
            new("sortFieldId", "uuid"), new("sortCatalogFieldId", "uuid")],
            ["POST api/organization/forms/{id}/records/search"], "business.forms.records")
            with { ExternalText = ["items[].values", "items[].respondent"] },
        Define(Get, [FormId, new("recordId", "uuid", true)],
            ["GET api/organization/forms/{id}/records/{recordId}"], "business.forms.records.detail")
            with { ExternalText = ["values", "respondent"] },
        Define(Search, [FormId, CapabilityParameter.Page, CapabilityParameter.PageSize, new("search", "string"),
            new("submittedFromUtc", "utc"), new("submittedToUtc", "utc"), CapabilityParameter.WithFields("filters",
                [.. RecordFilters.Fields!, CapabilityParameter.Array("state", new("item", "string", Values: VisibleStates), VisibleStates.Length)]),
            new("sort", "string", Values: [.. SearchFormRecordsRequest.SortableFields.SelectMany(field => new[] { field, "-" + field })]),
            new("sortFieldId", "uuid"), new("sortCatalogFieldId", "uuid")],
            ["POST api/organization/forms/{id}/records/search"], "business.forms.records", 2)
            with { ExternalText = ["items[].values", "items[].respondent"] },
        Define(Get, [FormId, new("recordId", "uuid", true)],
            ["GET api/organization/forms/{id}/records/{recordId}"], "business.forms.records.detail", 2)
            with { ExternalText = ["values", "respondent"] },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Overview => await ExecuteOverviewAsync(arguments, ct),
            Columns => await ExecuteColumnsAsync(arguments, ct),
            Search => await ExecuteSearchAsync(capability.Version, arguments, ct),
            Get => await ExecuteGetAsync(capability.Version, arguments, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a form record capability."),
        };
    }

    private async Task<Result<CapabilityData>> ExecuteOverviewAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var forms = await definitions.ListOverviewAsync(new ListFormOverviewRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Search = arguments.Text("search"),
            Status = arguments.EnumValue<FormOverviewStatusFilter>("status"),
        }, ct);
        return forms.IsFailure ? forms.Error : CapabilityValue.Of(forms.Value, new(new
        {
            Items = forms.Value.Items.Take(CapabilityLimits.PageRows).ToArray(),
            forms.Value.TotalCount,
            forms.Value.HasNext,
            Partial = false,
        }, []));
    }

    private async Task<Result<CapabilityData>> ExecuteColumnsAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var columns = await records.GetColumnsAsync(arguments.Id(FormId.Name)!.Value, ct);
        return columns.IsFailure ? columns.Error : CapabilityValue.Of(columns.Value, new(new
        {
            Columns = columns.Value,
            Partial = false,
        }, []));
    }

    private async Task<Result<CapabilityData>> ExecuteSearchAsync(int version, CapabilityArguments arguments, CancellationToken ct)
    {
        var page = await records.SearchAsync(arguments.Id(FormId.Name)!.Value, SearchOf(version, arguments), ct);
        return page.IsFailure ? page.Error : CapabilityValue.Of(page.Value.Map(row => version == 2 ? (object)new
        {
            row.Id,
            row.DisplayNumber,
            State = row.State?.ToString(),
            row.VersionNumber,
            row.SubmittedAtUtc,
            row.Channel,
            row.Respondent,
            row.Companies,
            Values = Values(row.Values),
        } : new
        {
            row.Id,
            row.DisplayNumber,
            row.VersionNumber,
            row.SubmittedAtUtc,
            row.Channel,
            row.Respondent,
            row.Companies,
            Values = Values(row.Values),
        }), new(new
        {
            Items = page.Value.Items.Take(CapabilityLimits.PageRows).Select(row => version == 2 ? (object)new
            {
                row.Id,
                row.DisplayNumber,
                State = row.State?.ToString(),
                row.VersionNumber,
                row.SubmittedAtUtc,
                row.Channel,
                Values = AssistantValues(row.Values),
            } : new
            {
                row.Id,
                row.DisplayNumber,
                row.VersionNumber,
                row.SubmittedAtUtc,
                row.Channel,
                Values = AssistantValues(row.Values),
            }).ToArray(),
            page.Value.TotalCount,
            page.Value.HasNext,
            Partial = page.Value.Items.Count > CapabilityLimits.PageRows
                || page.Value.Items.Take(CapabilityLimits.PageRows).Any(row => IsPartial(row.Values)),
        }, Subjects(page.Value.Items.Select(row => row.Respondent))));
    }

    private async Task<Result<CapabilityData>> ExecuteGetAsync(int version, CapabilityArguments arguments, CancellationToken ct)
    {
        var record = await records.GetRecordAsync(arguments.Id(FormId.Name)!.Value, arguments.Id("recordId")!.Value, ct);
        return record.IsFailure ? record.Error : Project(record.Value, version);
    }

    private static Result<CapabilityData> Project(FormRecordDetailResponse row, int version) => CapabilityValue.Of(version == 2 ? (object)new
    {
        row.Id,
        row.DisplayNumber,
        State = row.State?.ToString(),
        row.VersionNumber,
        row.SubmittedAtUtc,
        row.Channel,
        row.Respondent,
        row.Companies,
        row.FormName,
        row.Questions,
        row.Titles,
        Values = Values(row.Values),
        row.SentBy,
        row.EnteredBy,
        row.ConversationId,
        row.ConversationInbox,
    } : new
    {
        row.Id,
        row.DisplayNumber,
        row.VersionNumber,
        row.SubmittedAtUtc,
        row.Channel,
        row.Respondent,
        row.Companies,
        row.FormName,
        row.Questions,
        row.Titles,
        Values = Values(row.Values),
        row.SentBy,
        row.EnteredBy,
        row.ConversationId,
        row.ConversationInbox,
    }, new(version == 2 ? (object)new
    {
        row.Id,
        row.DisplayNumber,
        State = row.State?.ToString(),
        row.VersionNumber,
        row.SubmittedAtUtc,
        row.Channel,
        row.FormName,
        row.Questions,
        Values = AssistantValues(row.Values),
        Partial = IsPartial(row.Values),
    } : new
    {
        row.Id,
        row.DisplayNumber,
        row.VersionNumber,
        row.SubmittedAtUtc,
        row.Channel,
        row.FormName,
        row.Questions,
        Values = AssistantValues(row.Values),
        Partial = IsPartial(row.Values),
    }, Subjects([row.Respondent])));

    private static Guid[] Subjects(IEnumerable<FormRecordRespondentResponse> respondents) =>
        [.. respondents.Where(row => row.Kind == FormRespondentKind.Member).Select(row => row.Id).OfType<Guid>().Distinct()];

    // Los valores abiertos pueden copiar nombres de otras cuentas. El turno recibe escalares y cantidades sin esas copias.
    private static bool Omitted(FormRecordValueResponse? value) =>
        value is FormRecordTextValueResponse or FormRecordChoicesValueResponse;

    private static bool IsPartial(IReadOnlyDictionary<Guid, FormRecordValueResponse?> values) =>
        values.Values.Any(value => Omitted(value) || value is FormRecordRowsValueResponse { Rows: not null });

    private static Dictionary<Guid, JsonElement?> AssistantValues(IReadOnlyDictionary<Guid, FormRecordValueResponse?> values) =>
        values.Where(pair => !Omitted(pair.Value))
            .ToDictionary(pair => pair.Key, pair => SerializeValue(pair.Value is FormRecordRowsValueResponse rows ? rows with { Rows = null } : pair.Value));

    private static Dictionary<Guid, JsonElement?> Values(IReadOnlyDictionary<Guid, FormRecordValueResponse?> values) =>
        values.ToDictionary(pair => pair.Key, pair => SerializeValue(pair.Value));

    private static JsonElement? SerializeValue(FormRecordValueResponse? value) => value switch
    {
        null => null,
        FormRecordFilesValueResponse files => JsonSerializer.SerializeToElement(new
        {
            kind = "files",
            count = files.Files.Count,
            answered = files.Files.Count > 0
        }, JsonSerializerOptions.Web),
        FormRecordLocationValueResponse => JsonSerializer.SerializeToElement(new { kind = "location", answered = true }, JsonSerializerOptions.Web),
        FormRecordRowsValueResponse { Rows: { } items } rows => JsonSerializer.SerializeToElement(new
        {
            kind = "rows",
            rows.Count,
            Rows = items.Select(item => new { item.Position, Values = Values(item.Values) }).ToArray(),
        }, JsonSerializerOptions.Web),
        _ => JsonSerializer.SerializeToElement(value, JsonSerializerOptions.Web),
    };

    private static SearchFormRecordsRequest SearchOf(int version, CapabilityArguments arguments)
    {
        var filters = arguments.Nested("filters");
        var received = filters?.Nested("received");
        var fromUtc = arguments.Instant("submittedFromUtc");
        var toUtc = arguments.Instant("submittedToUtc");
        return new SearchFormRecordsRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            Sort = arguments.Text("sort"),
            SortFieldId = arguments.Id("sortFieldId"),
            SortCatalogFieldId = arguments.Id("sortCatalogFieldId"),
            Filters = new FormRecordFiltersInput(filters?.Text("search") ?? arguments.Text("search"),
                filters?.Items("companies", value => value.GetString()!),
                filters?.Items("respondents", value => RespondentOf(new CapabilityArguments(value))),
                filters?.Items("versions", value => value.GetInt32()),
                received is not null ? new FormRecordReceivedInput(received.EnumValue<FormRecordReceivedPreset>("preset"),
                    received.Instant("fromUtc"), received.Instant("toUtc")) : LegacyReceived(fromUtc, toUtc),
                filters?.Items<FormRecordConditionInput?>("conditions", value => ConditionOf(new CapabilityArguments(value))))
            {
                State = version == 2 ? filters?.Items("state", value => Enum.Parse<FormRecordState>(value.GetString()!)) : null,
                Channel = filters?.Items("channel", value => value.GetString()!),
            },
        };
    }

    private static FormRecordReceivedInput? LegacyReceived(DateTime? fromUtc, DateTime? toUtc) =>
        fromUtc is not null || toUtc is not null ? new(null, fromUtc, toUtc) : null;

    private static FormRecordRespondentInput RespondentOf(CapabilityArguments value) =>
        new(value.EnumValue<FormRespondentKind>("kind"), value.Id("id"));

    private static FormRecordConditionInput ConditionOf(CapabilityArguments value) =>
        new(value.Id("fieldId"), value.Text("operator"), value.Items("values", item => item.GetString()!));

    private static ReadCapability Define(string key, IReadOnlyList<CapabilityParameter> parameters,
        IReadOnlyList<string> routes, string screen, int version = 1) =>
        new(key, version, Access.Business, [Permissions.Forms.RecordsRead], "forms", parameters)
        {
            Exposure = CapabilityExposure.Organization,
            Routes = routes,
            Screen = screen,
        };
}

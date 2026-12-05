using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// E15 · B4 (decisión 264, precisiones 2 y 8): <see cref="FormRecordFiltersPolicy"/> decide los filtros y el orden de la planilla
/// contra el esquema fijo del pedido: las versiones en que existía cada pregunta, «Sin empresa», «Cargó», el rango con fin exclusivo en
/// la zona de quien mira y el orden solo por columnas que ordenan; lo inválido es <c>Forms.RecordFilter.Invalid</c> con su campo. Desde
/// la B6, también las dimensiones de las facetas.
/// </summary>
public sealed class FormRecordFiltersPolicyTests
{
    private const string BuenosAires = "America/Argentina/Buenos_Aires";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly Guid _v1 = Guid.NewGuid();
    private readonly Guid _v2 = Guid.NewGuid();
    private readonly Guid _text = Guid.NewGuid();
    private readonly Guid _retired = Guid.NewGuid();
    private readonly Guid _notes = Guid.NewGuid();
    private readonly Guid _number = Guid.NewGuid();
    private readonly Guid _yesNo = Guid.NewGuid();
    private readonly Guid _multi = Guid.NewGuid();
    private readonly Guid _client = Guid.NewGuid();
    private readonly Guid _catalog = Guid.NewGuid();
    private readonly Guid _quota = Guid.NewGuid();
    private readonly Guid _taxId = Guid.NewGuid();

    // 23:30 del 3 de diciembre en Buenos Aires (UTC−3): «hoy» todavía es el 3.
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 2, 30, 0, TimeSpan.Zero));

    [Fact]
    public void Each_condition_carries_the_versions_that_asked_its_question()
    {
        var query = Decide(Filters(conditions:
        [
            new FormRecordConditionInput(_number, "answered", null),
            new FormRecordConditionInput(_text, "notAsked", null),
        ]));

        Assert.True(query.IsSuccess);
        Assert.Collection(query.Value.Conditions,
            number => Assert.True(number.AskedInVersionIds.SetEquals([_v2])),
            text => Assert.True(text.AskedInVersionIds.SetEquals([_v1, _v2])));
        Assert.True(query.Value.VersionIds.SetEquals([_v1, _v2]));
    }

    [Fact]
    public void A_condition_on_a_question_the_form_never_had_is_invalid_at_its_position()
    {
        var result = Decide(Filters(conditions:
        [
            new FormRecordConditionInput(_text, "answered", null),
            new FormRecordConditionInput(Guid.NewGuid(), "answered", null),
        ]));

        AssertInvalid(result, "conditions.1");
    }

    // La tabla de verdad en memoria: la misma que FormRecordsTests compara contra el SQL.
    [Fact]
    public void Answered_unanswered_and_not_asked_count_zero_and_false_as_answers()
    {
        var record = Guid.NewGuid();
        var zero = FormRecordValue.ForNumber(record, _number, 0m);
        var no = FormRecordValue.ForYesNo(record, _yesNo, false);
        var query = Decide(Filters(conditions:
        [
            new FormRecordConditionInput(_number, "answered", null),
            new FormRecordConditionInput(_number, "unanswered", null),
            new FormRecordConditionInput(_number, "notAsked", null),
            new FormRecordConditionInput(_yesNo, "answered", null),
        ]));

        Assert.True(query.IsSuccess);
        var (answered, unanswered, notAsked, yesNoAnswered) = (query.Value.Conditions[0].Condition, query.Value.Conditions[1].Condition,
            query.Value.Conditions[2].Condition, query.Value.Conditions[3].Condition);
        Assert.True(answered.Matches(askedInVersion: true, [zero]));
        Assert.True(yesNoAnswered.Matches(askedInVersion: true, [no]));
        Assert.False(unanswered.Matches(askedInVersion: true, [zero]));
        Assert.False(notAsked.Matches(askedInVersion: true, [zero]));
        Assert.True(unanswered.Matches(askedInVersion: true, []));
        Assert.False(notAsked.Matches(askedInVersion: true, []));
        Assert.False(answered.Matches(askedInVersion: false, []));
        Assert.True(unanswered.Matches(askedInVersion: false, []));
        Assert.True(notAsked.Matches(askedInVersion: false, []));
    }

    [Theory]
    [InlineData(FormRecordReceivedPreset.Today, "2026-12-03T03:00:00Z", "2026-12-04T03:00:00Z")]
    [InlineData(FormRecordReceivedPreset.Last7Days, "2026-11-27T03:00:00Z", "2026-12-04T03:00:00Z")]
    [InlineData(FormRecordReceivedPreset.ThisMonth, "2026-12-01T03:00:00Z", "2027-01-01T03:00:00Z")]
    public void A_preset_resolves_in_the_viewer_zone_with_an_exclusive_end(FormRecordReceivedPreset preset, string from, string to)
    {
        var query = Decide(Filters(received: new FormRecordReceivedInput(preset, null, null)), timeZoneId: BuenosAires);

        Assert.True(query.IsSuccess);
        Assert.Equal(DateTimeOffset.Parse(from, CultureInfo.InvariantCulture).UtcDateTime, query.Value.FromUtc);
        Assert.Equal(DateTimeOffset.Parse(to, CultureInfo.InvariantCulture).UtcDateTime, query.Value.ToUtc);
    }

    [Fact]
    public void An_explicit_range_keeps_its_utc_bounds()
    {
        var from = new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc);
        var query = Decide(Filters(received: new FormRecordReceivedInput(null, from, null)));

        Assert.True(query.IsSuccess);
        Assert.Equal(from, query.Value.FromUtc);
        Assert.Null(query.Value.ToUtc);
    }

    [Fact]
    public void An_inverted_or_incomplete_range_is_invalid()
    {
        // Invertido, vacío, sin Utc, preset con fechas y preset sin zona de quien mira.
        (FormRecordReceivedInput Received, string? TimeZoneId)[] cases =
        [
            (new(null, Utc(2026, 12, 2), Utc(2026, 12, 1)), BuenosAires),
            (new(null, Utc(2026, 12, 1), Utc(2026, 12, 1)), BuenosAires),
            (new(null, null, null), BuenosAires),
            (new(null, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified), null), BuenosAires),
            (new(FormRecordReceivedPreset.Today, Utc(2026, 12, 1), null), BuenosAires),
            (new(FormRecordReceivedPreset.Today, null, null), null),
        ];
        foreach (var (received, timeZoneId) in cases)
        {
            AssertInvalid(Decide(Filters(received: received), timeZoneId: timeZoneId), "received");
        }
    }

    [Fact]
    public void Without_sort_the_newest_go_first_and_names_ignore_case()
    {
        Assert.Equal(FormRecordSort.Default, Decide(null).Value.Sort);
        Assert.Equal(new FormRecordSort(FormRecordSortKey.Number, Descending: true), Decide(null, sort: "-NUMBER").Value.Sort);
        Assert.Equal(new FormRecordSort(FormRecordSortKey.Channel, Descending: false), Decide(null, sort: "channel").Value.Sort);
    }

    [Fact]
    public void A_question_sorts_by_its_value_type()
    {
        Assert.Equal(FormRecordSortValueType.Number, Decide(null, "field", _number).Value.Sort.ValueType);
        Assert.Equal(FormRecordSortValueType.Bool, Decide(null, "-field", _yesNo).Value.Sort.ValueType);
        var choice = Decide(null, "field", _client).Value.Sort;
        Assert.Equal((FormRecordSortKey.Field, FormRecordSortValueType.Text, _client), (choice.Key, choice.ValueType, choice.FieldId));
        Assert.Equal(FormRecordSortValueType.Text, Decide(null, "field", _retired).Value.Sort.ValueType);
    }

    [Fact]
    public void A_sealed_number_sorts_as_a_number_and_a_sealed_text_as_text()
    {
        var quota = Decide(null, "-catalogField", _client, _quota).Value.Sort;
        Assert.Equal(new FormRecordSort(FormRecordSortKey.CatalogField, true, _client, _quota, FormRecordSortValueType.Number), quota);
        Assert.Equal(FormRecordSortValueType.Text, Decide(null, "catalogField", _client, _taxId).Value.Sort.ValueType);
    }

    [Fact]
    public void A_column_that_does_not_sort_is_invalid()
    {
        AssertInvalid(Decide(null, "field", _multi), "sort");
        AssertInvalid(Decide(null, "field", Guid.NewGuid()), "sort");
        AssertInvalid(Decide(null, "field"), "sort");
        AssertInvalid(Decide(null, "catalogField", _client, Guid.NewGuid()), "sort");
        AssertInvalid(Decide(null, "catalogField", _client), "sort");
        AssertInvalid(Decide(null, "respondentName"), "sort");
    }

    [Fact]
    public void Without_company_and_respondents_split_by_kind()
    {
        var company = Guid.NewGuid();
        var member = Guid.NewGuid();
        var contact = Guid.NewGuid();
        var query = Decide(Filters(
            companies: [FormRecordFiltersInput.WithoutCompany, company.ToString()],
            respondents: [new(FormRespondentKind.Member, member), new(FormRespondentKind.Contact, contact)]));

        Assert.True(query.IsSuccess);
        Assert.True(query.Value.WithoutCompany);
        Assert.Equal(company, Assert.Single(query.Value.CompanyIds));
        Assert.Equal(member, Assert.Single(query.Value.MemberIds));
        Assert.Equal(contact, Assert.Single(query.Value.ContactIds));
        Assert.True(query.Value.FiltersCompanies && query.Value.FiltersRespondents);
        AssertInvalid(Decide(Filters(companies: ["otra"])), "companies");
        AssertInvalid(Decide(Filters(respondents: [new(null, member)])), "respondents");
    }

    [Fact]
    public void Versions_map_to_the_fixed_ids_and_an_unknown_number_brings_nothing()
    {
        Assert.Equal(_v1, Assert.Single(Decide(Filters(versions: [1, 99])).Value.FilterVersionIds!));
        Assert.Empty(Decide(Filters(versions: [99])).Value.FilterVersionIds!);
        Assert.Null(Decide(Filters()).Value.FilterVersionIds);
    }

    [Fact]
    public void Search_looks_only_at_the_long_texts_of_the_fixed_versions_also_a_removed_one()
    {
        var search = Decide(Filters(search: "  frío ")).Value.Search!;

        Assert.Equal("frío", search.Text);
        // B12: solo las preguntas «Texto largo», para que la lectura entre por (TenantId, FieldId) y no recorra toda la organización.
        Assert.Equal(_notes, Assert.Single(search.FieldIds));
        Assert.Null(Decide(Filters(search: "   ")).Value.Search);
    }

    [Fact]
    public void Facet_dimensions_come_once_in_their_order_and_a_question_of_another_form_is_invalid()
    {
        var schema = Schema();

        var decided = FormRecordFiltersPolicy.DecideDimensions(schema,
            ["Company", " respondent ", "version", "received", $"FIELD:{_multi:N}", "company", $"field:{_multi:D}", $"field:{_retired}"],
            "dimensions");

        Assert.True(decided.IsSuccess);
        Assert.Equal(["company", "respondent", "version", "received", $"field:{_multi:D}", $"field:{_retired:D}"],
            decided.Value.Select(dimension => dimension.Key));
        Assert.Equal(
            [FormRecordFacetKind.Company, FormRecordFacetKind.Respondent, FormRecordFacetKind.Version, FormRecordFacetKind.Received,
                FormRecordFacetKind.Field, FormRecordFacetKind.Field],
            decided.Value.Select(dimension => dimension.Kind));
        // Una pregunta retirada también cuenta: sus respuestas viejas se filtran igual.
        Assert.Equal(_retired, decided.Value[^1].FieldId);
        Assert.Empty(FormRecordFiltersPolicy.DecideDimensions(schema, null, "dimensions").Value);

        AssertInvalid(FormRecordFiltersPolicy.DecideDimensions(schema, ["empresa"], "dimensions"), "dimensions");
        AssertInvalid(FormRecordFiltersPolicy.DecideDimensions(schema, [$"field:{Guid.NewGuid()}"], "dimension"), "dimension");
        AssertInvalid(FormRecordFiltersPolicy.DecideDimensions(schema, ["field:", null], "dimensions"), "dimensions");
    }

    private Result<FormRecordQuery> Decide(FormRecordFiltersInput? filters, string? sort = null, Guid? sortFieldId = null,
        Guid? sortCatalogFieldId = null, string? timeZoneId = null) =>
        new FormRecordFiltersPolicy(new TimeZoneService(_clock), _clock)
            .Decide(Schema(), filters, sort, sortFieldId, sortCatalogFieldId, timeZoneId);

    private static FormRecordFiltersInput Filters(string? search = null, IReadOnlyList<string>? companies = null,
        IReadOnlyList<FormRecordRespondentInput>? respondents = null, IReadOnlyList<int>? versions = null,
        FormRecordReceivedInput? received = null, IReadOnlyList<FormRecordConditionInput?>? conditions = null) =>
        new(search, companies, respondents, versions, received, conditions);

    // v1 preguntó un texto, uno que después se quitó, unas notas que también se quitaron y el cliente; v2 (la activa) suma un número,
    // un sí o no y «elegir varias».
    private FormRecordSchema Schema()
    {
        var v1 = Serialize(
            Question(_text, FormQuestionType.ShortText, "Nombre"),
            Question(_retired, FormQuestionType.ShortText, "Viejo"),
            Question(_notes, FormQuestionType.LongText, "Notas"),
            Question(_client, FormQuestionType.Choice, "Cliente", _catalog));
        var v2 = Serialize(
            Question(_text, FormQuestionType.ShortText, "Nombre"),
            Question(_number, FormQuestionType.Number, "Litros"),
            Question(_yesNo, FormQuestionType.YesNo, "¿Urgente?"),
            Question(_multi, FormQuestionType.MultiChoice, "Fallas", options: [new(Guid.NewGuid(), "Frío")]),
            Question(_client, FormQuestionType.Choice, "Cliente", _catalog));
        return FormRecordColumnsBuilder.Build(new FormRecordSchemaSourceRow(
            Guid.NewGuid(), "Visita", "VIS", _v2,
            [new FormRecordVersionSnapshotRow(_v1, 1, "Visita", v1), new FormRecordVersionSnapshotRow(_v2, 2, "Visita", v2)],
            [],
            new Dictionary<Guid, FormRecordCatalogSummaryRow>
            {
                [_catalog] = new(_catalog, "Clientes", FormCatalogSource.Manual, FormCatalogValueType.Text,
                [
                    new FormCatalogField(_quota, "cupo", "Cupo", FormCatalogFieldType.DecimalNumber, null, false, false, null, null, null,
                        Position: 0, IsActive: true),
                    new FormCatalogField(_taxId, "cuit", "CUIT", FormCatalogFieldType.Text, null, false, false, 20, null, null,
                        Position: 1, IsActive: true),
                ]),
            }));
    }

    private static FormDraftQuestion Question(Guid fieldId, FormQuestionType type, string label, Guid? catalogId = null,
        IReadOnlyList<FormDraftChoice>? options = null) =>
        new(fieldId, type, label, Help: null, Required: false, MaxLength: type == FormQuestionType.ShortText ? 80 : null,
            Decimals: type == FormQuestionType.Number ? 0 : null, MinSelections: null, MaxSelections: null, CatalogId: catalogId,
            Presentation: null, Options: options ?? []);

    private static string Serialize(params FormDraftQuestion[] questions) => JsonSerializer.Serialize(questions, JsonOptions);

    private static DateTime Utc(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static void AssertInvalid<T>(Result<T> result, string field)
    {
        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal(FormRecordFilterErrors.InvalidCode, error.Code);
        Assert.Equal([field], error.Errors.Keys);
    }
}

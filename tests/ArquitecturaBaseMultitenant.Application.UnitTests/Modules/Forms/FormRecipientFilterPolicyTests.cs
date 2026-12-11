using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Phones;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Los filtros por destinatario en el borrador (E16, B7): cada motivo de <c>RecipientFilterInvalid</c> apunta a su filtro; el valor
/// fijo se lee con la cultura del pedido y se valida contra su fuente (lección 3), salvo la opción que el filtro ya tenía guardada;
/// según quien lo recibe pide un campo «De un catálogo» y un dato de la misma fuente, y no va en un formulario solo para clientes;
/// editar un filtro conserva la identidad de la pregunta, y la lectura trae los nombres.
/// </summary>
public sealed class FormRecipientFilterPolicyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly Guid Stores = Guid.NewGuid();
    private static readonly Guid Members = Guid.NewGuid();
    private static readonly Guid Zones = Guid.NewGuid();
    private static readonly Guid Centro = Guid.NewGuid();
    private static readonly Guid Retired = Guid.NewGuid();
    private static readonly Guid Foreign = Guid.NewGuid();

    private static readonly FormCatalogField Zone = Field("zona", "Zona", FormCatalogFieldType.Catalog, Zones);
    private static readonly FormCatalogField Route = Field("reparto", "Reparto", FormCatalogFieldType.Catalog, Zones);
    private static readonly FormCatalogField Cold = Field("frio", "Frío", FormCatalogFieldType.YesNo);
    private static readonly FormCatalogField Size = Field("tamanio", "Tamaño", FormCatalogFieldType.WholeNumber);
    private static readonly FormCatalogField Brand = Field("marca", "Marca", FormCatalogFieldType.Text);
    private static readonly FormCatalogField Notes = Field("nota", "Nota", FormCatalogFieldType.Text) with { Role = FormCatalogFieldRole.Data };
    private static readonly FormCatalogField Removed = Field("rubro", "Rubro", FormCatalogFieldType.Text) with { IsActive = false };

    private static readonly FormPersonDataActiveRow ZoneData = new(Guid.NewGuid(), "Zona", FormPersonDataType.Catalog, Zones, "zona");
    private static readonly FormPersonDataActiveRow RegionData = new(Guid.NewGuid(), "Región", FormPersonDataType.Catalog, Guid.NewGuid(), "region");
    private static readonly FormPersonDataActiveRow FileData = new(Guid.NewGuid(), "Legajo", FormPersonDataType.Text, null, "legajo");

    [Theory]
    [InlineData("later")]
    [InlineData("multiple")]
    [InlineData("wrong-catalog")]
    [InlineData("source-in-block")]
    [InlineData("dependent-in-block")]
    [InlineData("target-field-not-catalog")]
    [InlineData("missing-source")]
    public async Task A_dependent_list_requires_a_top_level_single_choice_source_from_the_right_catalog(string reason)
    {
        var source = Question(Zones) with { FieldId = Guid.NewGuid() };
        var dependent = Question(Stores, new FormRecipientFilterInput(
            reason == "target-field-not-catalog" ? Brand.Id : Zone.Id, FormRecipientFilterMode.Answer, null, null,
            reason == "missing-source" ? null : source.FieldId));
        source = reason switch
        {
            "multiple" => source with { Type = FormQuestionType.MultiChoice },
            "wrong-catalog" => source with { CatalogId = Stores },
            "source-in-block" => source with { RowsOf = Guid.NewGuid() },
            _ => source,
        };
        if (reason == "dependent-in-block") dependent = dependent with { RowsOf = Guid.NewGuid() };
        var index = reason == "later" ? 0 : 1;
        IReadOnlyList<FormQuestionInput> questions = index == 0 ? [dependent, source] : [source, dependent];

        var decided = await Policy().DecideAsync(questions, FormAudience.Employees, null, Ct);

        Assert.Equal(FormDraftErrors.DependentListInvalidCode, decided.Error.Code);
        Assert.Equal([$"questions.{index}.recipientFilters.0"], Assert.IsType<ValidationError>(decided.Error).Errors.Keys);
    }

    [Fact]
    public async Task A_dependent_list_is_rejected_in_a_customers_only_form()
    {
        var source = Question(Zones) with { FieldId = Guid.NewGuid() };
        var dependent = Question(Stores, new FormRecipientFilterInput(Zone.Id, FormRecipientFilterMode.Answer, null, null,
            source.FieldId));

        var decided = await Policy().DecideAsync([source, dependent], FormAudience.Customers, null, Ct);

        Assert.Equal(FormDraftErrors.DependentListForCustomersCode, decided.Error.Code);
        Assert.Equal(["questions.1"], Assert.IsType<ValidationError>(decided.Error).Errors.Keys);
    }

    [Theory]
    [InlineData("data-role")]
    [InlineData("removed-field")]
    [InlineData("unknown-field")]
    [InlineData("option-of-another-source")]
    [InlineData("retired-option")]
    [InlineData("value-of-another-type")]
    [InlineData("recipient-on-a-text-field")]
    [InlineData("data-with-another-source")]
    [InlineData("data-of-text")]
    [InlineData("inactive-data")]
    public async Task Each_reason_of_RecipientFilterInvalid_points_at_its_filter(string reason)
    {
        var decided = await Policy().DecideAsync([Text(), Question(Stores, Fixed(Size, "10"), Invalid(reason))],
            FormAudience.Employees, current: null, Ct);

        AssertInvalid(decided.Error, "questions.1.recipientFilters.1");
    }

    [Theory]
    [InlineData("repeated-field")]
    [InlineData("fixed-without-value")]
    [InlineData("value-too-long")]
    [InlineData("recipient-without-data")]
    [InlineData("without-mode")]
    [InlineData("without-field")]
    public void A_filter_without_its_shape_is_rejected_before_the_transaction(string reason) =>
        AssertInvalid(FormRecipientFilterPolicy.CheckShape([Text(), Question(Stores, Fixed(Size, "10"), Misshapen(reason))]),
            "questions.1.recipientFilters.1");

    [Fact]
    public async Task A_question_that_is_not_of_a_manual_catalog_cannot_filter()
    {
        var ownOptions = new FormQuestionInput(null, FormQuestionType.Choice, "Zona", null, true, null, null, null, null, null, null,
            [new FormChoiceInput(null, "Centro")], [Fixed(Brand, "Mayorista")]);
        AssertInvalid(FormRecipientFilterPolicy.CheckShape([Text(), ownOptions]), "questions.1.recipientFilters.0");

        var ofMembers = await Policy().DecideAsync([Question(Members, Fixed(Brand, "Mayorista"))], FormAudience.Employees, null, Ct);
        AssertInvalid(ofMembers.Error, "questions.0.recipientFilters.0");
    }

    [Fact]
    public async Task A_customers_only_form_filters_with_fixed_values_but_not_by_recipient()
    {
        var fixedOnly = await Policy().DecideAsync([Question(Stores, Fixed(Zone, Centro.ToString()))], FormAudience.Customers, null, Ct);
        var byRecipient = await Policy().DecideAsync([Text(), Question(Stores, Recipient(Zone, ZoneData.Id))], FormAudience.Customers,
            null, Ct);

        Assert.True(fixedOnly.IsSuccess);
        Assert.Equal(FormDraftErrors.RecipientFilterForCustomersCode, byRecipient.Error.Code);
        Assert.Equal(["questions.1"], Assert.IsType<ValidationError>(byRecipient.Error).Errors.Keys);
    }

    [Fact]
    public async Task The_fixed_value_is_read_with_the_request_culture_and_kept_as_its_canonical_text()
    {
        var decided = await InCultureAsync("es-AR", () => Policy().DecideAsync(
            [Text(), Question(Stores, Fixed(Zone, $" {Centro.ToString().ToUpperInvariant()} "), Fixed(Cold, "si"), Fixed(Size, "1500"),
                Fixed(Brand, "  Mayorista "), Recipient(Route, ZoneData.Id))],
            FormAudience.Both, null, Ct));

        Assert.True(decided.IsSuccess);
        Assert.Null(decided.Value[0]);
        Assert.Equal(
            [
                FormRecipientFilter.Fixed(Zone.Id, Centro.ToString("D")),
                FormRecipientFilter.Fixed(Cold.Id, "true"),
                FormRecipientFilter.Fixed(Size.Id, "1500"),
                FormRecipientFilter.Fixed(Brand.Id, "Mayorista"),
                FormRecipientFilter.Recipient(Route.Id, ZoneData.Id),
            ],
            decided.Value[1]!);
    }

    [Fact]
    public async Task A_saved_fixed_option_is_kept_after_it_is_retired_but_a_new_one_must_be_active()
    {
        var questionId = Guid.NewGuid();
        var current = new FormDraft(FormDraft.CurrentFormat, FormAudience.Employees, "Enviar",
            [new FormDraftQuestion(questionId, FormQuestionType.Choice, "Sucursal", null, true, null, null, null, null, Stores, null, [],
                [FormRecipientFilter.Fixed(Zone.Id, Retired.ToString("D"))])], []);

        var kept = await Policy().DecideAsync([Question(Stores, Fixed(Zone, Retired.ToString())) with { FieldId = questionId }],
            FormAudience.Employees, current, Ct);
        var added = await Policy().DecideAsync([Question(Stores, Fixed(Zone, Retired.ToString()))], FormAudience.Employees, current, Ct);

        Assert.True(kept.IsSuccess);
        AssertInvalid(added.Error, "questions.0.recipientFilters.0");
    }

    [Fact]
    public void Editing_a_filter_keeps_the_question_identity_and_the_draft_writes_it_as_the_readers_expect()
    {
        var definition = FormDefinition.Create("Pedido", "PED", FormAudience.Employees, "Enviar",
            [DraftQuestion(null, FormRecipientFilter.Fixed(Zone.Id, Centro.ToString("D")))], []).Value;
        var questionId = Assert.Single(definition.ReadDraft().Questions).FieldId;

        var saved = definition.SaveDraft("Pedido", "PED", FormAudience.Employees, "Enviar",
            [DraftQuestion(questionId, FormRecipientFilter.Recipient(Route.Id, ZoneData.Id))], [], isPrefixLocked: true,
            publishedFieldIds: new HashSet<Guid> { questionId });

        Assert.True(saved.Value.Changed);
        var question = Assert.Single(saved.Value.Draft.Questions);
        Assert.Equal(questionId, question.FieldId);
        Assert.Equal([FormRecipientFilter.Recipient(Route.Id, ZoneData.Id)], question.RecipientFilters!);
        Assert.Contains($"\"recipientFilters\":[{{\"fieldId\":\"{Route.Id}\",\"mode\":\"recipient\",\"personDataId\":\"{ZoneData.Id}\"}}]",
            definition.Draft, StringComparison.Ordinal);
        Assert.DoesNotContain("recipientFilters", FormDefinition.Create("Pedido", "PED", FormAudience.Employees, "Enviar",
            [DraftQuestion(null)], []).Value.Draft, StringComparison.Ordinal);
    }

    [Fact]
    public void The_domain_rejects_filters_out_of_a_catalog_question_or_on_the_same_field_twice()
    {
        var notOfCatalog = FormDefinition.Create("Pedido", "PED", FormAudience.Employees, "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Nota", null, false, null, null, null, null, null, null, null,
                [FormRecipientFilter.Fixed(Brand.Id, "Mayorista")])], []);
        var twice = FormDefinition.Create("Pedido", "PED", FormAudience.Employees, "Enviar",
            [DraftQuestion(null, FormRecipientFilter.Fixed(Zone.Id, Centro.ToString("D")), FormRecipientFilter.Recipient(Zone.Id, ZoneData.Id))], []);

        AssertInvalid(notOfCatalog.Error, "questions.0.recipientFilters.0");
        AssertInvalid(twice.Error, "questions.0.recipientFilters.1");
    }

    [Fact]
    public async Task Reading_names_the_field_the_data_and_the_value_in_the_request_culture()
    {
        var question = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.Choice, "Sucursal", null, true, null, null, null, null,
            Stores, null, [],
            [
                FormRecipientFilter.Fixed(Zone.Id, Centro.ToString("D")),
                FormRecipientFilter.Fixed(Cold.Id, "true"),
                FormRecipientFilter.Fixed(Size.Id, "1500"),
                FormRecipientFilter.Recipient(Route.Id, ZoneData.Id),
            ]);
        var plain = new FormDraftQuestion(Guid.NewGuid(), FormQuestionType.ShortText, "Nota", null, false, 80, null, null, null, null,
            null, []);

        var described = await InCultureAsync("es-AR", () => Policy().DescribeAsync([plain, question], Ct));

        var filters = Assert.Single(described, pair => pair.Key == question.FieldId).Value;
        Assert.Single(described);
        Assert.Equal(
            [("Zona", null, "Centro"), ("Frío", null, "Sí"), ("Tamaño", null, "1.500"), ("Reparto", "Zona", null)],
            filters.Select(filter => (filter.FieldName, filter.PersonDataName, filter.ValueLabel)));
        Assert.Empty(await Policy().DescribeAsync([plain], Ct));
    }

    private static FormRecipientFilterInput Invalid(string reason) => reason switch
    {
        "data-role" => Fixed(Notes, "Mayorista"),
        "removed-field" => Fixed(Removed, "Mayorista"),
        "unknown-field" => new(Guid.NewGuid(), FormRecipientFilterMode.Fixed, null, "Mayorista"),
        "option-of-another-source" => Fixed(Zone, Foreign.ToString()),
        "retired-option" => Fixed(Zone, Retired.ToString()),
        "value-of-another-type" => Fixed(Cold, "quizás"),
        "recipient-on-a-text-field" => Recipient(Brand, ZoneData.Id),
        "data-with-another-source" => Recipient(Zone, RegionData.Id),
        "data-of-text" => Recipient(Zone, FileData.Id),
        "inactive-data" => Recipient(Zone, Guid.NewGuid()),
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    private static FormRecipientFilterInput Misshapen(string reason) => reason switch
    {
        "repeated-field" => Fixed(Size, "20"),
        "fixed-without-value" => new(Brand.Id, FormRecipientFilterMode.Fixed, null, "  "),
        "value-too-long" => Fixed(Brand, new string('a', FormsTextLimits.FieldTextLength + 1)),
        "recipient-without-data" => new(Zone.Id, FormRecipientFilterMode.Recipient, null, null),
        "without-mode" => new(Brand.Id, null, null, "Mayorista"),
        "without-field" => new(null, FormRecipientFilterMode.Fixed, null, "Mayorista"),
        _ => throw new ArgumentOutOfRangeException(nameof(reason)),
    };

    private static void AssertInvalid(Error? error, string field)
    {
        Assert.NotNull(error);
        Assert.Equal(FormDraftErrors.RecipientFilterInvalidCode, error.Code);
        Assert.Equal([field], Assert.IsType<ValidationError>(error).Errors.Keys);
    }

    private static FormRecipientFilterInput Fixed(FormCatalogField field, string value) =>
        new(field.Id, FormRecipientFilterMode.Fixed, null, value);

    private static FormRecipientFilterInput Recipient(FormCatalogField field, Guid dataId) =>
        new(field.Id, FormRecipientFilterMode.Recipient, dataId, null);

    private static FormQuestionInput Text() =>
        new(null, FormQuestionType.ShortText, "Nota", null, false, 80, null, null, null, null, null, null);

    private static FormQuestionInput Question(Guid catalogId, params FormRecipientFilterInput[] filters) =>
        new(null, FormQuestionType.Choice, "Sucursal", null, true, null, null, null, null, catalogId, null, null, filters);

    private static FormDraftQuestionInput DraftQuestion(Guid? fieldId, params FormRecipientFilter[] filters) =>
        new(fieldId, FormQuestionType.Choice, "Sucursal", null, true, null, null, null, null, Stores, null, null,
            filters.Length == 0 ? null : filters);

    private static FormCatalogField Field(string key, string name, FormCatalogFieldType type, Guid? source = null) =>
        new(Guid.NewGuid(), key, name, type, source, false, false, null, null, null, 0, true, FormCatalogFieldRole.Filter);

    private static FormRecipientFilterPolicy Policy()
    {
        var catalogs = InterfaceStub.Of<IFormCatalogReader>(new()
        {
            [nameof(IFormCatalogReader.FindPresentationAsync)] = args => Task.FromResult<FormCatalogPresentationRow?>((Guid)args[0]! switch
            {
                var id when id == Stores => new(FormCatalogField.ToJson([Zone, Route, Cold, Size, Brand, Notes, Removed]), "{}"),
                var id when id == Members => new("[]", "{}"),
                _ => null,
            }),
            [nameof(IFormCatalogReader.ListOptionsByIdsAsync)] = args => Task.FromResult<IReadOnlyList<FormCatalogOptionRow>>(
                (Guid)args[0]! != Zones ? [] : [.. ((IReadOnlyCollection<Guid>)args[1]!).Select(Option).OfType<FormCatalogOptionRow>()]),
        });
        var personData = InterfaceStub.Of<IFormPersonDataReader>(new()
        {
            [nameof(IFormPersonDataReader.ListActiveAsync)] = _ =>
                Task.FromResult<IReadOnlyList<FormPersonDataActiveRow>>([ZoneData, RegionData, FileData]),
        });
        return new FormRecipientFilterPolicy(catalogs, personData, new FormCatalogFieldValuePolicy(Formatter()),
            new FormCatalogFieldOptionPolicy(catalogs));
    }

    private static FormCatalogOptionRow? Option(Guid id) =>
        id == Centro ? new(Centro, "C", "C", "Centro", 0, true)
        : id == Retired ? new(Retired, "V", "V", "Viejo", 1, false)
        : null;

    private static DisplayFormatter Formatter()
    {
        var catalog = new JsonReferenceDataCatalog();
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-06T15:00:00Z", CultureInfo.InvariantCulture));
        return new DisplayFormatter(catalog, catalog, catalog, catalog, catalog, new LibPhoneNumberDisplayFormatter(),
            new TimeZoneService(clock), clock);
    }

    private static async Task<T> InCultureAsync<T>(string culture, Func<Task<T>> run)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            return await run();
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
}

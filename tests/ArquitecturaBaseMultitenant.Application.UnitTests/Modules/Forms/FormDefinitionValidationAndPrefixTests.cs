using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation.Validators;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

/// <summary>
/// Validación previa a la UoW del listado, el alta y el borrador de un formulario (E14, B3), incluyendo el rango de «elegir varias»
/// (T13), los títulos de sección (T24) y la resolución del prefijo libre o bloqueado (<see cref="FormPrefixResolver"/>).
/// </summary>
public sealed class FormDefinitionValidationAndPrefixTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("name")]
    [InlineData("-name")]
    [InlineData("questionCount")]
    [InlineData("-questionCount")]
    [InlineData("status")]
    [InlineData("-status")]
    [InlineData("updatedAtUtc")]
    [InlineData("-updatedAtUtc")]
    public async Task List_validator_accepts_every_sortable_column_in_both_directions(string sort)
    {
        var invalid = await RequestValidator.ValidateAsync(
            new ListFormsRequest { Sort = sort, Status = FormStatusFilter.Published },
            [new ListFormsRequestValidator()],
            Ct);

        Assert.Null(invalid);
    }

    [Fact]
    public async Task List_validator_rejects_unknown_sort_and_invalid_status_filter()
    {
        var invalid = await RequestValidator.ValidateAsync(
            new ListFormsRequest { Sort = "prefix", Status = (FormStatusFilter)99 },
            [new ListFormsRequestValidator()],
            Ct);

        Assert.NotNull(invalid);
        Assert.Equal(["sort", "status"], invalid.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task List_and_overview_validators_accept_deactivated_and_overview_rejects_an_unknown_status()
    {
        Assert.Null(await RequestValidator.ValidateAsync(
            new ListFormsRequest { Status = FormStatusFilter.Deactivated }, [new ListFormsRequestValidator()], Ct));
        Assert.Null(await RequestValidator.ValidateAsync(
            new ListFormOverviewRequest { Status = FormOverviewStatusFilter.Deactivated }, [new ListFormOverviewRequestValidator()], Ct));

        var invalid = await RequestValidator.ValidateAsync(
            new ListFormOverviewRequest { Status = (FormOverviewStatusFilter)99 }, [new ListFormOverviewRequestValidator()], Ct);

        Assert.NotNull(invalid);
        Assert.Equal(["status"], invalid.Errors.Keys);
    }

    [Fact]
    public async Task Create_and_update_validators_require_header_fields_and_enforce_text_limits()
    {
        var createFailure = await RequestValidator.ValidateAsync(
            new CreateFormRequest(null, null, null, new string('b', FormsTextLimits.SubmitLabel + 1), null, null),
            [new CreateFormRequestValidator()],
            Ct);

        Assert.NotNull(createFailure);
        Assert.Equal(["audience", "name", "submitLabel"], createFailure.Errors.Keys.Order(StringComparer.Ordinal));
        var submitMessage = Assert.Single(createFailure.Errors["submitLabel"]);
        Assert.Contains("80", submitMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("{MaxLength}", submitMessage, StringComparison.Ordinal);

        var updateFailure = await RequestValidator.ValidateAsync(
            new UpdateFormDraftRequest(Guid.CreateVersion7(), new string('n', FormsTextLimits.FormName + 1), null,
                (FormAudience)99, null, null, null, null),
            [new UpdateFormDraftRequestValidator()],
            Ct);

        Assert.NotNull(updateFailure);
        Assert.Equal(["audience", "name", "prefix", "questions", "version"],
            updateFailure.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Draft_text_limits_are_length_rules_the_contract_publishes_and_keep_their_messages()
    {
        // El contrato publica el tope de una regla de largo (269): el botón final lo toma del validador del alta y del borrador.
        foreach (var descriptor in new[] { new CreateFormRequestValidator().CreateDescriptor(), new UpdateFormDraftRequestValidator().CreateDescriptor() })
        {
            var submit = Assert.Single(descriptor.GetValidatorsForMember(nameof(CreateFormRequest.SubmitLabel))
                .Select(rule => rule.Validator).OfType<ILengthValidator>());
            Assert.Equal(FormsTextLimits.SubmitLabel, submit.Max);
        }

        var atLimit = new FormQuestionInput(null, FormQuestionType.Choice, new string('l', FormsTextLimits.QuestionLabel),
            new string('h', FormsTextLimits.QuestionHelp), true, null, null, null, null, null, null,
            [new FormChoiceInput(null, new string('o', FormsTextLimits.ChoiceLabel))]);
        var overLimit = atLimit with
        {
            Label = new string('l', FormsTextLimits.QuestionLabel + 1),
            Help = new string('h', FormsTextLimits.QuestionHelp + 1),
            Options = [new FormChoiceInput(null, new string('o', FormsTextLimits.ChoiceLabel + 1))],
        };

        Assert.Null(await RequestValidator.ValidateAsync(
            new CreateFormRequest("Control", null, FormAudience.Both, new string('b', FormsTextLimits.SubmitLabel), [atLimit], []),
            [new CreateFormRequestValidator()],
            Ct));

        var failure = await RequestValidator.ValidateAsync(
            new UpdateFormDraftRequest(Guid.CreateVersion7(), "Control", "CTL", FormAudience.Both,
                new string('b', FormsTextLimits.SubmitLabel + 1), [overLimit], [], 1),
            [new UpdateFormDraftRequestValidator()],
            Ct);

        Assert.NotNull(failure);
        var questionInvalid = FormsTexts.Get(FormDraftErrors.QuestionInvalidCode);
        Assert.Equal(["questions.0.help", "questions.0.label", "questions.0.options.0.label", "submitLabel"],
            failure.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([questionInvalid], failure.Errors["questions.0.label"]);
        Assert.Equal([questionInvalid], failure.Errors["questions.0.help"]);
        Assert.Equal([questionInvalid], failure.Errors["questions.0.options.0.label"]);
        var submitMessage = Assert.Single(failure.Errors["submitLabel"]);
        Assert.Contains("80", submitMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("{MaxLength}", submitMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-1, 2, true)]
    [InlineData(0, 0, false)]
    [InlineData(3, 2, true)]
    [InlineData(1, 21, true)]
    [InlineData(0, 2, true)]
    [InlineData(1, 2, false)]
    public async Task Validators_reject_invalid_multi_choice_ranges_on_the_question_field(int min, int max, bool required)
    {
        var question = new FormQuestionInput(null, FormQuestionType.MultiChoice, "Fallas", null, required, null, null, min, max,
            null, null, [new FormChoiceInput(null, "Motor")]);

        var createFailure = await RequestValidator.ValidateAsync(
            new CreateFormRequest("Control", "CTL", FormAudience.Employees, "Enviar", [question], []),
            [new CreateFormRequestValidator()],
            Ct);
        Assert.NotNull(createFailure);
        Assert.Equal(["questions.0"], createFailure.Errors.Keys);
        Assert.Equal([FormsTexts.Get(FormDraftErrors.QuestionInvalidCode)], createFailure.Errors["questions.0"]);

        var updateFailure = await RequestValidator.ValidateAsync(
            new UpdateFormDraftRequest(Guid.CreateVersion7(), "Control", "CTL", FormAudience.Employees, "Enviar", [question], [], 1),
            [new UpdateFormDraftRequestValidator()],
            Ct);
        Assert.NotNull(updateFailure);
        Assert.Equal(["questions.0"], updateFailure.Errors.Keys);
    }

    [Fact]
    public async Task Validators_accept_valid_multi_choice_and_reject_selection_bounds_on_other_types_or_bad_titles()
    {
        var validMulti = new FormQuestionInput(null, FormQuestionType.MultiChoice, "Fallas", null, true, null, null, 1, 3,
            null, null, [new FormChoiceInput(null, "Motor"), new FormChoiceInput(null, "Frenos")]);

        var ok = await RequestValidator.ValidateAsync(
            new CreateFormRequest("Control", null, FormAudience.Both, "Enviar", [validMulti],
                [new FormSectionTitleInput(null, "Revisión", 0), new FormSectionTitleInput(null, "Cierre", 1)]),
            [new CreateFormRequestValidator()],
            Ct);
        Assert.Null(ok);

        var boundsOnText = new FormQuestionInput(null, FormQuestionType.ShortText, "Notas", null, false, 80, null, 0, 2,
            null, null, []);
        var badTitles = new[]
        {
            new FormSectionTitleInput(null, new string('t', FormsTextLimits.SectionTitle + 1), 1),
            new FormSectionTitleInput(null, "Atrás", 0),
            new FormSectionTitleInput(null, "Fuera", 5),
        };

        var failure = await RequestValidator.ValidateAsync(
            new UpdateFormDraftRequest(Guid.CreateVersion7(), "Control", "CTL", FormAudience.Both, "Enviar",
                [boundsOnText], badTitles, 1),
            [new UpdateFormDraftRequestValidator()],
            Ct);

        Assert.NotNull(failure);
        Assert.Contains("questions.0", failure.Errors.Keys);
        Assert.Contains("titles.0.text", failure.Errors.Keys);
        Assert.Contains("titles.1.start", failure.Errors.Keys);
        Assert.Contains("titles.2.start", failure.Errors.Keys);
    }

    [Fact]
    public async Task Validators_reject_null_items_inside_questions_options_and_titles_without_throwing()
    {
        var withNullOption = new FormQuestionInput(null, FormQuestionType.Choice, "Tipo", null, true, null, null, null, null,
            null, null, [null!]);

        var failure = await RequestValidator.ValidateAsync(
            new CreateFormRequest("Control", null, FormAudience.Both, "Enviar", [null!, withNullOption], [null!]),
            [new CreateFormRequestValidator()],
            Ct);

        Assert.NotNull(failure);
        Assert.Contains("questions.0", failure.Errors.Keys);
        Assert.Contains("questions.1.options.0", failure.Errors.Keys);
        Assert.Contains("titles.0", failure.Errors.Keys);
    }

    [Fact]
    public async Task Prefix_resolver_suggests_next_free_prefix_and_validates_explicit_locked_and_taken_prefixes()
    {
        var reader = new StubFormReader(["VIS", "VIS2", "OTRO"]);
        var resolver = new FormPrefixResolver(reader);

        var suggested = await resolver.ResolveForCreateAsync("Árboles de visita", null, Ct);
        Assert.True(suggested.IsSuccess);
        Assert.Equal("ARB", suggested.Value);

        var collided = await resolver.ResolveForCreateAsync("Visita a cliente", null, Ct);
        Assert.True(collided.IsSuccess);
        Assert.Equal("VIS3", collided.Value);

        var fallback = await resolver.ResolveForCreateAsync("123 ---", null, Ct);
        Assert.True(fallback.IsSuccess);
        Assert.Equal("FRM", fallback.Value);

        var taken = await resolver.ResolveForCreateAsync("Visita", "OTRO", Ct);
        Assert.True(taken.IsFailure);
        Assert.Equal(FormDefinitionErrors.PrefixTakenCode, taken.Error.Code);

        var invalid = await resolver.ResolveForCreateAsync("Visita", "1mal", Ct);
        Assert.True(invalid.IsFailure);
        Assert.Equal(FormDefinitionErrors.PrefixInvalidCode, invalid.Error.Code);

        var definition = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [], []).Value;
        Assert.True((await resolver.ValidateChangeAsync(definition, "VIS", isPrefixLocked: true, Ct)).IsSuccess);

        var locked = await resolver.ValidateChangeAsync(definition, "NUEVO", isPrefixLocked: true, Ct);
        Assert.True(locked.IsFailure);
        Assert.Equal(FormDefinitionErrors.PrefixLockedCode, locked.Error.Code);

        var renameTaken = await resolver.ValidateChangeAsync(definition, "OTRO", isPrefixLocked: false, Ct);
        Assert.True(renameTaken.IsFailure);
        Assert.Equal(FormDefinitionErrors.PrefixTakenCode, renameTaken.Error.Code);
    }

    private sealed class StubFormReader(IReadOnlyCollection<string> prefixes) : IFormReader
    {
        private readonly HashSet<string> _prefixes = [.. prefixes];

        public Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, string>> ListNamesAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct) =>
            Task.FromResult(_prefixes.Contains(prefix));

        public Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<string>>(_prefixes);

        public Task<IReadOnlyList<Guid>> ListVersionIdsAsync(Guid formId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormVersionOfFormRow>> ListVersionsOfFormsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(Guid formId, Guid? after, int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlySet<Guid>> ListPublishedFieldIdsAsync(Guid formId, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<Guid>>(new HashSet<Guid>());

        public Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<FormCatalogUsedByRow>> ListUsingCatalogAsync(Guid catalogId, CatalogUsedByRequest request, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormCatalogFieldUsageRow>> ListCatalogFieldUsagesAsync(Guid catalogId,
            IReadOnlyCollection<Guid>? fieldIds = null, int maxPerField = FormCatalogLimits.MaxFieldUsages,
            CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByRecordsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByFiltersAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<bool> ExistsAsync(Guid formId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormPublicationCheckContextRow?> FindPublicationCheckContextAsync(Guid formId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormStoredPublicationRow?> FindPublicationAsync(Guid formId, Guid publicationId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormFailedPublicationRow>> ListFailedPublicationsAsync(int limit, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormStoredRecordSnapshotRow?> FindRecordBySourceKeyAsync(string sourceKey, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<FormStoredRecordSnapshotRow>> ListRecordsByIdsAsync(IReadOnlyCollection<Guid> recordIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyDictionary<Guid, string>> ListCatalogNamesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormStoredPublishedVersionRow?> FindPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(
            IReadOnlyCollection<FormAudience> audiences, PagedRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(
            Guid? formId, Guid versionId, IReadOnlyCollection<FormAudience> audiences, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}

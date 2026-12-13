using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Crea una definición de formulario con su fila de estado y su prefijo, y aplica la edición del borrador y del prefijo dentro de la
/// UoW del servicio (E14, B3 y B4).
/// </summary>
internal sealed class FormDraftEditor(
    IFormDefinitionRepository repository,
    FormLogicPolicy logic,
    IFormCatalogReader catalogReader,
    IFormPersonDataRepository personData,
    IPermissionService permissions,
    ICurrentUser user,
    FormRecipientFilterPolicy recipientFilters,
    FormPrefixResolver prefixes)
{
    /// <summary>Los catálogos distintos que nombran las preguntas del pedido: se bloquean antes de leerlos.</summary>
    public static IReadOnlyList<Guid> CatalogIdsOf(IReadOnlyList<FormQuestionInput>? questions) =>
        [.. (questions ?? []).Select(question => question?.CatalogId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct()];

    /// <summary>
    /// Toma, en el orden de la precisión 6 (E16), el bloqueo de los datos de las personas que nombran los filtros según quien lo
    /// recibe, el mismo que toma quien los define: nadie le cambia el tipo o la fuente a uno, ni lo da de baja, mientras el borrador lo
    /// valida y lo guarda. Después, el de cada catálogo referenciado en las preguntas del pedido y, si alguna lleva un filtro fijo,
    /// también el de las fuentes de sus campos (129): la opción que nombra no se borra mientras se guarda, como la que elige una
    /// respuesta.
    /// </summary>
    public async Task LockReferencesAsync(IReadOnlyList<FormQuestionInput>? questions, CancellationToken ct)
    {
        var ids = CatalogIdsOf(questions);
        if (ids.Count == 0) return;
        var filters = (questions ?? []).SelectMany(question => question?.RecipientFilters ?? []).OfType<FormRecipientFilterInput>()
            .ToArray();
        Guid[] dataIds = [.. filters.Where(filter => filter.Mode == FormRecipientFilterMode.Recipient)
            .Select(filter => filter.PersonDataId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct()];
        if (dataIds.Length > 0) await personData.LockDataAsync(dataIds, ct);
        await logic.LockCatalogsAsync(ids, filters.Any(filter => filter.Mode == FormRecipientFilterMode.Fixed), ct);
    }

    /// <summary>
    /// Verifica que cada catálogo referenciado exista en la organización (<see cref="FormDraftErrors.CatalogUnavailable"/> para uno
    /// inexistente o ajeno, permitiendo dados de baja o no usables según §6b.1) y que una presentación propia solo aparezca en uno a
    /// mano y no use <c>value</c> en uno de texto. Vincular una pregunta a un catálogo, o cambiarle el catálogo, pide
    /// <c>formcatalogs.read</c>, como el combo de la pantalla; sin él, el catálogo no está disponible para esa persona, que sí puede
    /// guardar el borrador con las preguntas que ya estaban vinculadas (<paramref name="currentDraft"/>).
    /// </summary>
    public async Task<Result> ValidateCatalogsAsync(IReadOnlyList<FormQuestionInput>? questions, FormDraft? currentDraft,
        CancellationToken ct, bool requireActive = false, Guid? authoringOwner = null)
    {
        var validated = await ValidateCatalogSourcesAsync(questions, currentDraft, ct, requireActive, authoringOwner);
        return validated.IsFailure ? Result.Failure(validated.Error) : Result.Success();
    }

    internal async Task<Result<Dictionary<Guid, FormCatalogFieldSourceRow>>> ValidateCatalogSourcesAsync(
        IReadOnlyList<FormQuestionInput>? questions, FormDraft? currentDraft, CancellationToken ct,
        bool requireActive = false, Guid? authoringOwner = null)
    {
        if (questions is not { Count: > 0 }) return new Dictionary<Guid, FormCatalogFieldSourceRow>();
        var ids = CatalogIdsOf(questions);
        var linked = (currentDraft?.Questions ?? [])
            .Where(question => question.CatalogId is not null)
            .ToDictionary(question => question.FieldId, question => question.CatalogId!.Value);
        bool? canLinkCatalogs = null;
        var found = ids.Count == 0
            ? []
            : (await catalogReader.ListFieldSourcesAsync(ids, ct)).ToDictionary(row => row.Id);

        for (var index = 0; index < questions.Count; index++)
        {
            var question = questions[index];
            if (question is null) return FormDraftErrors.QuestionInvalid(index);
            if (question.CatalogId is not { } catalogId) continue;
            if (question.Type is not (FormQuestionType.Choice or FormQuestionType.MultiChoice) || catalogId == Guid.Empty)
                return FormDraftErrors.QuestionInvalid(index);
            if (!found.TryGetValue(catalogId, out var catalog) || requireActive && !catalog.IsActive)
                return FormDraftErrors.CatalogUnavailable(index);
            var alreadyLinked = question.FieldId is { } fieldId && linked.TryGetValue(fieldId, out var linkedId) && linkedId == catalogId;
            if (!alreadyLinked && !(canLinkCatalogs ??= await CanReadCatalogsAsync(authoringOwner ?? user.UserId, ct)))
                return FormDraftErrors.CatalogUnavailable(index);

            if (question.Presentation is { } own)
            {
                if (catalog.Source != FormCatalogSource.Manual)
                    return FormDraftErrors.QuestionInvalid(index);
                if (catalog.ValueType == FormCatalogValueType.Text
                    && (own.Title.Contains(FormCatalogPresentation.Value, StringComparer.Ordinal)
                        || own.Description.Contains(FormCatalogPresentation.Value, StringComparer.Ordinal)))
                {
                    return FormDraftErrors.QuestionInvalid(index);
                }
            }
        }

        return found;
    }

    /// <summary>
    /// Los filtros por destinatario de cada pregunta del pedido, decididos contra su catálogo y los datos de las personas (E16), en el
    /// orden de las preguntas. Va después de <see cref="ValidateCatalogsAsync"/>, con los catálogos ya bloqueados.
    /// </summary>
    public Task<Result<IReadOnlyList<IReadOnlyList<FormRecipientFilter>?>>> DecideRecipientFiltersAsync(
        IReadOnlyList<FormQuestionInput>? questions, FormAudience audience, FormDraft? currentDraft, CancellationToken ct) =>
        recipientFilters.DecideAsync(questions, audience, currentDraft, ct);

    private Task<bool> CanReadCatalogsAsync(CancellationToken ct) => CanReadCatalogsAsync(user.UserId, ct);

    private Task<bool> CanReadCatalogsAsync(Guid? owner, CancellationToken ct) => owner is { } userId
        ? permissions.HasPermissionAsync(userId, Permissions.Forms.CatalogsRead, ct)
        : Task.FromResult(false);

    /// <summary>Comprueba fuera de la UoW las reglas puras del alta (prefijo explícito, topes de preguntas/opciones y forma).</summary>
    public static Error? CheckBeforeCreate(CreateFormRequest request)
    {
        var probe = BuildNewDraft(request);
        return probe.IsFailure ? probe.Error : FormRecipientFilterPolicy.CheckShape(request.Questions);
    }

    internal static Result<FormDefinition> BuildNewDraft(CreateFormRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Prefix is not null && !FormDefinition.IsValidPrefix(request.Prefix)) return FormDefinitionErrors.PrefixInvalid;
        var questions = ToDraftQuestions(request.Questions, recipientFilters: null);
        if (questions.IsFailure) return questions.Error;
        return FormDefinition.Create(request.Name, request.Prefix ?? FormDefinition.DefaultPrefixRoot,
            request.Audience!.Value, request.SubmitLabel, questions.Value, ToDraftTitles(request.Titles), request.Reading);
    }

    /// <summary>Comprueba fuera de la UoW el formato del prefijo y los topes puros de preguntas y opciones del borrador.</summary>
    public static Error? CheckBeforeUpdate(UpdateFormDraftRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!FormDefinition.IsValidPrefix(request.Prefix))
            return FormDefinitionErrors.PrefixInvalid;

        var questions = request.Questions ?? [];
        if (questions.Count(question => question?.Type != FormQuestionType.Rows) > FormDraft.MaxQuestions)
            return FormDraftErrors.TooManyQuestions;
        if (questions.Count > FormDraft.MaxQuestions + 1)
            return FormDraftErrors.RowsInvalid(FormDraft.MaxQuestions + 1);

        for (var index = 0; index < questions.Count; index++)
        {
            var question = questions[index];
            if (question is null) return FormDraftErrors.QuestionInvalid(index);
            var optionsCount = question.Options?.Count ?? 0;
            var isChoice = question.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice;
            if (isChoice && question.CatalogId is null)
            {
                var maxOptions = question.Type == FormQuestionType.MultiChoice
                    ? FormDraft.MaxMultiChoiceOptions
                    : FormDraft.MaxChoiceOptions;
                if (optionsCount > maxOptions) return FormDraftErrors.TooManyOptions(index);
            }
        }

        return FormRecipientFilterPolicy.CheckShape(questions);
    }

    /// <summary>
    /// Antes de los catálogos, como siempre: el prefijo fijado no cambia, y uno nuevo tiene que estar libre en la organización,
    /// contando los borrados.
    /// </summary>
    public Task<Result> ValidatePrefixChangeAsync(FormDefinition definition, string? requestedPrefix, bool isPrefixLocked,
        CancellationToken ct) => prefixes.ValidateChangeAsync(definition, requestedPrefix, isPrefixLocked, ct);

    /// <summary>Después de tomar los locks de referencias y de prefijo, usa el mismo editor que el alta.</summary>
    internal async Task<Result<FormDefinition>> CreateValidatedAsync(CreateFormRequest request, CancellationToken ct,
        bool requireActiveCatalogs = false, Guid? authoringOwner = null)
    {
        var catalogsCheck = await ValidateCatalogsAsync(request.Questions, currentDraft: null, ct, requireActiveCatalogs, authoringOwner);
        if (catalogsCheck.IsFailure) return catalogsCheck.Error;
        var filters = await DecideRecipientFiltersAsync(request.Questions, request.Audience!.Value, currentDraft: null, ct);
        return filters.IsFailure ? filters.Error : await CreateAsync(request, filters.Value, ct, authoringOwner);
    }

    /// <summary>Con el prefijo pedido, si está libre, o sin él con el que se propone desde el nombre (E14, §4).</summary>
    public async Task<Result<FormDefinition>> CreateAsync(CreateFormRequest request,
        IReadOnlyList<IReadOnlyList<FormRecipientFilter>?> recipientFilters, CancellationToken ct, Guid? authoringOwner = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var prefix = await prefixes.ResolveForCreateAsync(request.Name, request.Prefix, ct);
        if (prefix.IsFailure) return prefix.Error;
        var questions = await ReadQuestionsAsync(request.Questions, recipientFilters, previousDraft: null, ct);
        if (questions.IsFailure) return questions.Error;
        var created = FormDefinition.Create(request.Name, prefix.Value, request.Audience!.Value, request.SubmitLabel,
            questions.Value, ToDraftTitles(request.Titles), request.Reading);
        if (created.IsFailure) return created.Error;
        var invalid = await logic.CheckCatalogReferencesAsync(created.Value.ReadDraft(), null,
            token => CanReadCatalogsAsync(authoringOwner ?? user.UserId, token), ct);
        if (invalid is not null) return invalid;

        repository.Add(created.Value);
        repository.AddState(FormDefinitionState.Create(created.Value.Id));
        return created.Value;
    }

    public async Task<Result<FormDraft>> SaveAsync(FormDefinition definition, UpdateFormDraftRequest request, bool isPrefixLocked,
        IReadOnlySet<Guid> publishedFieldIds, IReadOnlyList<IReadOnlyList<FormRecipientFilter>?> recipientFilters, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(request);

        var previous = definition.ReadDraft();
        var questions = await ReadQuestionsAsync(request.Questions, recipientFilters, previous, ct);
        if (questions.IsFailure) return questions.Error;
        var saved = definition.SaveDraft(request.Name, request.Prefix!, request.Audience!.Value, request.SubmitLabel,
            questions.Value, ToDraftTitles(request.Titles), isPrefixLocked, publishedFieldIds, request.AppOnly, request.ReadingSupplied, request.Reading);
        if (saved.IsFailure) return saved.Error;
        var invalid = await logic.CheckCatalogReferencesAsync(saved.Value.Draft, previous, CanReadCatalogsAsync, ct);
        if (invalid is not null) return invalid;

        var offerChanged = request.OfferWhen is { } offer ? definition.SetOfferWhen(offer) : Result.Success(false);
        if (offerChanged.IsFailure) return offerChanged.Error;
        var supportsAutomaticLoad = FormAutoLoadPolicy.CanEnable(saved.Value.Draft.Reading, saved.Value.Draft.Questions);
        if (request.AutoLoad == true && !supportsAutomaticLoad) return FormDraftErrors.ReadingInvalid("autoLoad");
        var autoLoadChanged = request.AutoLoad is { } autoLoad ? definition.SetAutoLoad(autoLoad)
            : !supportsAutomaticLoad && definition.SetAutoLoad(false);
        if (saved.Value.Changed || offerChanged.Value || autoLoadChanged) repository.MarkUpdated(definition);
        else repository.Touch(definition);

        return saved.Value.Draft;
    }

    /// <summary>Las preguntas del borrador como se leen, con los filtros de cada una y sus nombres (E16), si los tiene.</summary>
    public static IReadOnlyList<FormQuestionResponse> ToQuestionResponses(IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>> recipientFilters) =>
        [.. questions.Select(question => new FormQuestionResponse(
            question.FieldId,
            question.Type,
            question.Label,
            question.Help,
            question.Required,
            question.MaxLength,
            question.Decimals,
            question.MinSelections,
            question.MaxSelections,
            question.CatalogId,
            question.Presentation is null ? null : new FormCatalogPresentationDetail(question.Presentation.Title, question.Presentation.Description),
            [.. question.Options.Select(option => new FormChoiceResponse(option.ChoiceId, option.Label))],
            recipientFilters.GetValueOrDefault(question.FieldId))
        {
            PhotoSource = question.PhotoSource,
            MinFiles = question.MinFiles,
            MaxFiles = question.MaxFiles,
            VisibleIf = question.VisibleIf is { Count: > 0 } conditions
                ? [.. conditions.Select(condition => new FormLogicConditionInput(condition.FieldId, condition.Operator, condition.Values))]
                : null,
            Calculation = FormLogicPolicy.DescribeCalculation(question.Calculation),
            Rows = question.Rows is { } rows ? new FormRowsInput(rows.MinRows, rows.MaxRows) : null,
            RowsOf = question.RowsOf,
        })];

    public static IReadOnlyList<FormSectionTitleResponse> ToTitleResponses(IReadOnlyList<FormDraftTitle> titles) =>
        [.. titles.Select(title => new FormSectionTitleResponse(title.TitleId, title.Text, title.Start))];

    private async Task<Result<IReadOnlyList<FormDraftQuestionInput>>> ReadQuestionsAsync(IReadOnlyList<FormQuestionInput>? questions,
        IReadOnlyList<IReadOnlyList<FormRecipientFilter>?>? recipientFilters, FormDraft? previousDraft, CancellationToken ct)
    {
        var mapped = ToDraftQuestions(questions, recipientFilters);
        if (mapped.IsFailure) return mapped.Error;
        return await logic.SealCurrenciesAsync(mapped.Value, previousDraft, ct);
    }

    private static Result<IReadOnlyList<FormDraftQuestionInput>> ToDraftQuestions(IReadOnlyList<FormQuestionInput>? questions,
        IReadOnlyList<IReadOnlyList<FormRecipientFilter>?>? recipientFilters)
    {
        if (questions is null) return Result.Success<IReadOnlyList<FormDraftQuestionInput>>([]);
        var result = new List<FormDraftQuestionInput>(questions.Count);
        for (var index = 0; index < questions.Count; index++)
        {
            if (questions[index] is not { Type: { } type, Required: { } required } question)
                return FormDraftErrors.QuestionInvalid(index);
            var calculation = FormLogicPolicy.ReadCalculation(index, question.Calculation);
            if (calculation.IsFailure) return calculation.Error;
            var conditions = FormLogicPolicy.ReadConditions(index, question.VisibleIf);
            if (conditions.IsFailure) return conditions.Error;
            if (question.Rows is not null && question.Rows is not { MinRows: not null, MaxRows: not null })
                return FormDraftErrors.RowsInvalid(index);
            var rows = question.Rows is { MinRows: { } min, MaxRows: { } max } ? new FormRowsRange(min, max) : null;
            var presentation = question.Presentation is { } own ? new FormCatalogPresentation(own.Title, own.Description) : null;
            result.Add(new FormDraftQuestionInput(question.FieldId, type, question.Label, question.Help, required,
                question.MaxLength, question.Decimals, question.MinSelections, question.MaxSelections, question.CatalogId, presentation,
                question.Options is null ? [] : [.. question.Options.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label, option.ClientChoiceId))],
                recipientFilters is not null && index < recipientFilters.Count ? recipientFilters[index] : null,
                question.PhotoSource, question.MinFiles, question.MaxFiles,
                conditions.Value, calculation.Value, rows, question.RowsOf, question.ClientFieldId));
        }
        return Result.Success<IReadOnlyList<FormDraftQuestionInput>>(result);
    }

    private static IReadOnlyList<FormDraftTitleInput> ToDraftTitles(IReadOnlyList<FormSectionTitleInput>? titles) =>
        titles is null ? [] : [.. titles.Select(title => new FormDraftTitleInput(title.TitleId, title.Text, title.Start!.Value))];
}

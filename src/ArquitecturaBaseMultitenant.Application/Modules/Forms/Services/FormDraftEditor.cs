using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Crea una definición de formulario con su fila de estado y aplica la edición del borrador dentro de la UoW del servicio (E14, B3 y B4).
/// </summary>
internal sealed class FormDraftEditor(
    IFormDefinitionRepository repository,
    IFormCatalogRepository catalogRepository,
    IFormCatalogReader catalogReader,
    IPermissionService permissions,
    ICurrentUser user)
{
    /// <summary>Los catálogos distintos que nombran las preguntas del pedido: se bloquean antes de leerlos.</summary>
    public static IReadOnlyList<Guid> CatalogIdsOf(IReadOnlyList<FormQuestionInput>? questions) =>
        [.. (questions ?? []).Select(question => question?.CatalogId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct()];

    /// <summary>Toma el bloqueo de cada catálogo referenciado en las preguntas del pedido.</summary>
    public Task LockCatalogsAsync(IReadOnlyList<FormQuestionInput>? questions, CancellationToken ct)
    {
        var ids = CatalogIdsOf(questions);
        return ids.Count == 0 ? Task.CompletedTask : catalogRepository.LockAsync(ids, ct);
    }

    /// <summary>
    /// Verifica que cada catálogo referenciado exista en la organización (<see cref="FormDraftErrors.CatalogUnavailable"/> para uno
    /// inexistente o ajeno, permitiendo dados de baja o no usables según §6b.1) y que una presentación propia solo aparezca en uno a
    /// mano y no use <c>value</c> en uno de texto. Vincular una pregunta a un catálogo, o cambiarle el catálogo, pide
    /// <c>formcatalogs.read</c>, como el combo de la pantalla; sin él, el catálogo no está disponible para esa persona, que sí puede
    /// guardar el borrador con las preguntas que ya estaban vinculadas (<paramref name="currentDraft"/>).
    /// </summary>
    public async Task<Result> ValidateCatalogsAsync(IReadOnlyList<FormQuestionInput>? questions, FormDraft? currentDraft,
        CancellationToken ct)
    {
        if (questions is not { Count: > 0 }) return Result.Success();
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
            if (!found.TryGetValue(catalogId, out var catalog))
                return FormDraftErrors.CatalogUnavailable(index);
            var alreadyLinked = question.FieldId is { } fieldId && linked.TryGetValue(fieldId, out var linkedId) && linkedId == catalogId;
            if (!alreadyLinked && !(canLinkCatalogs ??= await CanReadCatalogsAsync(ct)))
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

        return Result.Success();
    }

    private Task<bool> CanReadCatalogsAsync(CancellationToken ct) => user.UserId is { } userId
        ? permissions.HasPermissionAsync(userId, Permissions.Forms.CatalogsRead, ct)
        : Task.FromResult(false);

    /// <summary>Comprueba fuera de la UoW las reglas puras del alta (prefijo explícito, topes de preguntas/opciones y forma).</summary>
    public static Error? CheckBeforeCreate(CreateFormRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Prefix is not null && !FormDefinition.IsValidPrefix(request.Prefix))
            return FormDefinitionErrors.PrefixInvalid;

        var probe = FormDefinition.Create(request.Name, request.Prefix ?? FormDefinition.DefaultPrefixRoot,
            request.Audience!.Value, request.SubmitLabel, ToDraftQuestions(request.Questions), ToDraftTitles(request.Titles));
        return probe.IsFailure ? probe.Error : null;
    }

    /// <summary>Comprueba fuera de la UoW el formato del prefijo y los topes puros de preguntas y opciones del borrador.</summary>
    public static Error? CheckBeforeUpdate(UpdateFormDraftRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!FormDefinition.IsValidPrefix(request.Prefix))
            return FormDefinitionErrors.PrefixInvalid;

        var questions = request.Questions ?? [];
        if (questions.Count > FormDraft.MaxQuestions)
            return FormDraftErrors.TooManyQuestions;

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

        return null;
    }

    public Result<FormDefinition> Create(CreateFormRequest request, string prefix)
    {
        ArgumentNullException.ThrowIfNull(request);
        var created = FormDefinition.Create(request.Name, prefix, request.Audience!.Value, request.SubmitLabel,
            ToDraftQuestions(request.Questions), ToDraftTitles(request.Titles));
        if (created.IsFailure) return created.Error;

        repository.Add(created.Value);
        repository.AddState(FormDefinitionState.Create(created.Value.Id));
        return created.Value;
    }

    public Result<FormDraft> Save(FormDefinition definition, UpdateFormDraftRequest request, bool isPrefixLocked,
        IReadOnlySet<Guid> publishedFieldIds)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(request);

        var saved = definition.SaveDraft(request.Name, request.Prefix!, request.Audience!.Value, request.SubmitLabel,
            ToDraftQuestions(request.Questions), ToDraftTitles(request.Titles), isPrefixLocked, publishedFieldIds);
        if (saved.IsFailure) return saved.Error;

        if (saved.Value.Changed) repository.MarkUpdated(definition);
        else repository.Touch(definition);

        return saved.Value.Draft;
    }

    public static IReadOnlyList<FormQuestionResponse> ToQuestionResponses(IReadOnlyList<FormDraftQuestion> questions) =>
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
            [.. question.Options.Select(option => new FormChoiceResponse(option.ChoiceId, option.Label))]))];

    public static IReadOnlyList<FormSectionTitleResponse> ToTitleResponses(IReadOnlyList<FormDraftTitle> titles) =>
        [.. titles.Select(title => new FormSectionTitleResponse(title.TitleId, title.Text, title.Start))];

    private static IReadOnlyList<FormDraftQuestionInput> ToDraftQuestions(IReadOnlyList<FormQuestionInput>? questions) =>
        questions is null ? [] : [.. questions.Select(question => new FormDraftQuestionInput(
            question.FieldId,
            question.Type!.Value,
            question.Label,
            question.Help,
            question.Required!.Value,
            question.MaxLength,
            question.Decimals,
            question.MinSelections,
            question.MaxSelections,
            question.CatalogId,
            question.Presentation is null ? null : new FormCatalogPresentation(question.Presentation.Title, question.Presentation.Description),
            question.Options is null ? [] : [.. question.Options.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label))]))];

    private static IReadOnlyList<FormDraftTitleInput> ToDraftTitles(IReadOnlyList<FormSectionTitleInput>? titles) =>
        titles is null ? [] : [.. titles.Select(title => new FormDraftTitleInput(title.TitleId, title.Text, title.Start!.Value))];
}

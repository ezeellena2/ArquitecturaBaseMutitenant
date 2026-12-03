using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Crea una definición de formulario con su fila de estado y aplica la edición del borrador dentro de la UoW del servicio (E14, B3).
/// </summary>
internal sealed class FormDraftEditor(IFormDefinitionRepository repository)
{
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

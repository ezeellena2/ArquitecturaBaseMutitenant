using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;

/// <summary>
/// Reglas de forma previas a la UoW compartidas por el alta y el guardado del borrador de un formulario (E14, B3). Los topes de
/// negocio del borrador (<c>Forms.Draft.TooManyQuestions</c> y <c>TooManyOptions</c>) y el formato del prefijo los emite el dominio
/// con su código; acá se validan los campos obligatorios, el rango de «elegir varias» (T13) y los títulos de sección (T24).
/// </summary>
internal static class FormDraftInputRules
{
    private const int TechnicalCollectionCap = 500;
    private const string TitleBoundsKey = "Forms.Draft.TitleBounds";

    private static string QuestionInvalid => FormsTexts.Get(FormDraftErrors.QuestionInvalidCode);

    internal static void FormHeader<T>(this AbstractValidator<T> validator, Expression<Func<T, string?>> name,
        Expression<Func<T, FormAudience?>> audience, Expression<Func<T, string?>> submitLabel)
    {
        ArgumentNullException.ThrowIfNull(validator);
        validator.RuleFor(name).Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .MaximumLength(FormsTextLimits.FormName).WithMessage(_ => ValidationTexts.MaxLength);
        validator.RuleFor(audience).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
        validator.RuleFor(submitLabel)
            .Must((_, label, context) =>
            {
                context.MessageFormatter.AppendArgument("MaxLength", FormsTextLimits.SubmitLabel);
                return label is null || label.Length <= FormsTextLimits.SubmitLabel;
            })
            .WithMessage(_ => ValidationTexts.MaxLength);
    }

    internal static void QuestionsAndTitles<T>(this AbstractValidator<T> validator,
        Expression<Func<T, IReadOnlyList<FormQuestionInput>?>> questions,
        Expression<Func<T, IReadOnlyList<FormSectionTitleInput>?>> titles, bool questionsRequired)
    {
        ArgumentNullException.ThrowIfNull(validator);
        var questionsOf = questions.Compile();
        var titlesOf = titles.Compile();
        var eachQuestion = Each(questions);
        var eachTitle = Each(titles);

        if (questionsRequired)
        {
            validator.RuleFor(questions).NotNull().WithMessage(_ => ValidationTexts.Required);
        }

        validator.RuleFor(questions).Must(FewEnoughQuestions).WithMessage(_ => FormCatalogInputRules.TooMany);
        validator.RuleForEach(eachQuestion)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .ChildRules(Question)
            .When(request => FewEnoughQuestions(questionsOf(request)));
        validator.RuleForEach(eachQuestion)
            .Must(HasValidMultiChoiceRange).WithMessage(_ => QuestionInvalid)
            .When(request => FewEnoughQuestions(questionsOf(request)));

        validator.RuleFor(titles)
            .Must((request, list, context) =>
            {
                context.RootContextData[TitleBoundsKey] = new TitleBounds(list, questionsOf(request)?.Count ?? 0);
                return FewEnoughTitles(list);
            })
            .WithMessage(_ => FormCatalogInputRules.TooMany);
        validator.RuleForEach(eachTitle).NotNull().WithMessage(_ => ValidationTexts.Required)
            .ChildRules(Title)
            .When(request => FewEnoughTitles(titlesOf(request)) && FewEnoughQuestions(questionsOf(request)));
    }

    private static bool FewEnoughQuestions(IReadOnlyList<FormQuestionInput>? questions) =>
        questions is not { Count: > TechnicalCollectionCap };

    private static bool FewEnoughTitles(IReadOnlyList<FormSectionTitleInput>? titles) =>
        titles is not { Count: > FormDraft.MaxTitles };

    private static void Question(InlineValidator<FormQuestionInput> question)
    {
        question.RuleFor(input => input.Type).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .IsInEnum().WithMessage(_ => ValidationTexts.Required);
        question.RuleFor(input => input.Required).NotNull().WithMessage(_ => ValidationTexts.Required);
        question.RuleFor(input => input.Label)
            .Must(label => label is null || label.Length <= FormsTextLimits.QuestionLabel)
            .WithMessage(_ => QuestionInvalid);
        question.RuleFor(input => input.Help)
            .Must(help => help is null || help.Length <= FormsTextLimits.QuestionHelp)
            .WithMessage(_ => QuestionInvalid);
        question.RuleFor(input => input.Options)
            .Must(options => options is null || options.Count <= TechnicalCollectionCap)
            .WithMessage(_ => FormCatalogInputRules.TooMany);
        question.RuleForEach(input => input.Options)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .ChildRules(Option)
            .When(input => input.Options is not { Count: > TechnicalCollectionCap });
        question.RuleFor(input => input.Presentation)
            .ChildRules(presentation => Presentation(presentation!))
            .When(input => input.Presentation is not null);
    }

    private static void Option(InlineValidator<FormChoiceInput> option)
    {
        option.RuleFor(input => input.Label)
            .Must(label => label is null || label.Length <= FormsTextLimits.ChoiceLabel)
            .WithMessage(_ => QuestionInvalid);
    }

    private static void Presentation(InlineValidator<FormCatalogPresentationDetail> presentation)
    {
        presentation.RuleFor(input => input.Title).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(places => places!.Count <= FormCatalogLimits.MaxPresentationPlaces).WithMessage(_ => FormCatalogInputRules.TooMany);
        presentation.RuleFor(input => input.Description).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must(places => places!.Count <= FormCatalogLimits.MaxPresentationPlaces).WithMessage(_ => FormCatalogInputRules.TooMany);
        presentation.RuleForEach(input => input.Title).NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .When(input => input.Title is not { Count: > FormCatalogLimits.MaxPresentationPlaces });
        presentation.RuleForEach(input => input.Description).NotEmpty().WithMessage(_ => ValidationTexts.Required)
            .When(input => input.Description is not { Count: > FormCatalogLimits.MaxPresentationPlaces });
    }

    private static void Title(InlineValidator<FormSectionTitleInput> title)
    {
        title.RuleFor(input => input.Text)
            .MaximumLength(FormsTextLimits.SectionTitle).WithMessage(_ => ValidationTexts.MaxLength);
        title.RuleFor(input => input.Start).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage(_ => ValidationTexts.Required)
            .Must((item, start, context) => IsValidTitleStart(item, start!.Value, context))
            .WithMessage(_ => ValidationTexts.FilterInvalid);
    }

    private static bool HasValidMultiChoiceRange(FormQuestionInput? input)
    {
        if (input is null || input.Type is not { } type || !Enum.IsDefined(type) || input.Required is not { } required)
            return true;

        if (type != FormQuestionType.MultiChoice)
            return input.MinSelections is null && input.MaxSelections is null;

        if (input.MinSelections is not { } min || input.MaxSelections is not { } max) return false;
        if (min < 0 || max < 1 || min > max || max > FormDraft.MaxMultiChoiceOptions) return false;
        return required == (min > 0);
    }

    private static bool IsValidTitleStart(FormSectionTitleInput item, int start, ValidationContext<FormSectionTitleInput> context)
    {
        if (start < 0) return false;
        if (!context.RootContextData.TryGetValue(TitleBoundsKey, out var raw) || raw is not TitleBounds bounds || bounds.Titles is null)
            return true;
        if (start > bounds.QuestionCount) return false;

        var minStart = 0;
        foreach (var candidate in bounds.Titles)
        {
            if (ReferenceEquals(candidate, item)) return start >= minStart;
            if (candidate?.Start is { } prev && prev >= minStart && prev <= bounds.QuestionCount)
                minStart = prev;
        }

        return true;
    }

    private static Expression<Func<T, IEnumerable<TItem>?>> Each<T, TItem>(Expression<Func<T, IReadOnlyList<TItem>?>> list) =>
        Expression.Lambda<Func<T, IEnumerable<TItem>?>>(list.Body, list.Parameters);

    private sealed record TitleBounds(IReadOnlyList<FormSectionTitleInput>? Titles, int QuestionCount);
}

using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateDraftBuilder(FormLogicPolicy logic)
{
    /// <summary>Mantiene los ids locales y, al copiar, traduce solo las referencias a catálogos nuevos.</summary>
    public Task<Result<FormDraft>> BuildAsync(FormTemplateDraft draft, IReadOnlyDictionary<Guid, Guid>? catalogIds,
        CancellationToken ct) => BuildAsync(draft, catalogIds, null, ct);

    public async Task<Result<FormDraft>> BuildCopyAsync(FormTemplateDraft draft, IReadOnlyDictionary<Guid, FormTemplateCatalogCopy> catalogs,
        CancellationToken ct)
    {
        var catalogIds = catalogs.ToDictionary(pair => pair.Key, pair => pair.Value.Catalog.Id);
        var optionIds = catalogs.ToDictionary(pair => pair.Key,
            pair => pair.Value.Items.ToDictionary(item => item.CodeNormalized, item => item.Id, StringComparer.Ordinal));
        var built = await BuildAsync(draft, catalogIds, optionIds, ct);
        if (built.IsFailure || catalogIds.Count == 0) return built;
        return built.Value with { SourceTemplateCatalogs = catalogIds };
    }

    private async Task<Result<FormDraft>> BuildAsync(FormTemplateDraft draft, IReadOnlyDictionary<Guid, Guid>? catalogIds,
        Dictionary<Guid, Dictionary<string, Guid>>? optionIds, CancellationToken ct)
    {
        var parsed = ReadQuestions(draft.Questions, catalogIds, optionIds);
        if (parsed.IsFailure) return parsed.Error;
        var sealedQuestions = await logic.SealCurrenciesAsync(parsed.Value, null, ct);
        if (sealedQuestions.IsFailure) return sealedQuestions.Error;
        var built = FormDraft.FromTemplateInputs(draft.Audience, draft.SubmitLabel, sealedQuestions.Value,
            [.. draft.Titles.Select(title => new FormDraftTitleInput(title.TitleId, title.Text, title.Start))]);
        if (built.IsFailure || draft.Reading is null) return built;

        var reading = draft.Reading.ToReading();
        for (var index = 0; index < reading.Fields.Count; index++)
        {
            if (reading.Fields[index]?.CatalogMatch is not { CatalogFieldId: { } fieldId } match) continue;
            if (!draft.Catalogs.Any(catalog => catalog.CatalogRef == match.CatalogId && catalog.Fields.Any(field => field.Id == fieldId)))
                return FormDraftErrors.ReadingInvalid($"reading.fields.{index}.catalogMatch");
        }
        if (catalogIds is not null)
            reading = reading with { Fields = [.. reading.Fields.Select(field => RemapReadingField(field, catalogIds))] };
        var validated = FormReadingPolicy.Validate(reading, built.Value);
        if (validated.IsFailure) return validated.Error;
        var configured = validated.Value;
        if (optionIds is not null)
            configured = configured with
            {
                Fields = [.. configured.Fields.Select(field => field with
                {
                    LockedValidations = field.Validations.Count > 0 ? field.Validations : null,
                })],
            };
        return built.Value with { Reading = configured };
    }

    private static FormReadingField RemapReadingField(FormReadingField field, IReadOnlyDictionary<Guid, Guid> catalogs) =>
        field?.CatalogMatch is { } match && catalogs.TryGetValue(match.CatalogId, out var newId)
            ? field with { CatalogMatch = match with { CatalogId = newId } }
            : field!;

    private static Result<IReadOnlyList<FormDraftQuestionInput>> ReadQuestions(IReadOnlyList<FormTemplateQuestion> questions,
        IReadOnlyDictionary<Guid, Guid>? catalogIds, Dictionary<Guid, Dictionary<string, Guid>>? optionIds)
    {
        var result = new List<FormDraftQuestionInput>(questions.Count);
        var catalogRefs = new Dictionary<Guid, Guid>();
        foreach (var question in questions)
            if (question is { CatalogRef: { } catalog }) catalogRefs.TryAdd(question.FieldId, catalog);
        for (var index = 0; index < questions.Count; index++)
        {
            var question = questions[index];
            if (question?.Label is null) return FormDraftErrors.QuestionInvalid(index);
            var read = ReadQuestion(question, index, catalogIds, catalogRefs, optionIds);
            if (read.IsFailure) return read.Error;
            result.Add(read.Value);
        }

        return result;
    }

    private static Result<FormDraftQuestionInput> ReadQuestion(FormTemplateQuestion question, int index,
        IReadOnlyDictionary<Guid, Guid>? catalogIds, Dictionary<Guid, Guid> catalogRefs,
        Dictionary<Guid, Dictionary<string, Guid>>? optionIds)
    {
        var conditions = FormLogicPolicy.ReadConditions(index, question.VisibleIf);
        if (conditions.IsFailure) return conditions.Error;
        var calculation = FormLogicPolicy.ReadCalculation(index, question.Calculation);
        if (calculation.IsFailure) return calculation.Error;
        var catalog = question.CatalogRef;
        if (catalog is { } reference && catalogIds is not null)
        {
            if (!catalogIds.TryGetValue(reference, out var id)) return FormDraftErrors.CatalogUnavailable(index);
            catalog = id;
        }
        if (question.Options?.Any(option => option?.Label is null) == true) return FormDraftErrors.QuestionInvalid(index);
        var filters = ReadFilters(question.RecipientFilters, index);
        if (filters.IsFailure) return filters.Error;
        var rows = question.Rows is { MinRows: { } min, MaxRows: { } max } ? new FormRowsRange(min, max) : null;
        if (question.Rows is not null && rows is null) return FormDraftErrors.RowsInvalid(index);
        var translated = ReadOptionReferences(conditions.Value, index, catalogRefs, optionIds);
        if (translated.IsFailure) return translated.Error;
        return new FormDraftQuestionInput(question.FieldId, question.Type, question.Label, question.Help, question.Required,
            question.MaxLength, question.Decimals, question.MinSelections, question.MaxSelections, catalog,
            ToPresentation(question.Presentation),
            question.Options?.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label)).ToArray(), filters.Value,
            question.PhotoSource, question.MinFiles, question.MaxFiles, translated.Value, calculation.Value, rows, question.RowsOf);
    }

    private static Result<IReadOnlyList<FormLogicCondition>?> ReadOptionReferences(IReadOnlyList<FormLogicCondition>? conditions, int questionIndex,
        Dictionary<Guid, Guid> catalogRefs, Dictionary<Guid, Dictionary<string, Guid>>? optionIds)
    {
        if (conditions is null) return Result.Success<IReadOnlyList<FormLogicCondition>?>(null);
        var mapped = new List<FormLogicCondition>(conditions.Count);
        for (var index = 0; index < conditions.Count; index++)
        {
            var condition = conditions[index];
            if (condition.Operator is not (FormConditionOperators.In or FormConditionOperators.AnyOf) ||
                !catalogRefs.TryGetValue(condition.FieldId, out var catalog))
            {
                mapped.Add(condition);
                continue;
            }
            if (condition.Values.Any(string.IsNullOrWhiteSpace)) return FormDraftErrors.ConditionInvalid(questionIndex, index);
            var codes = condition.Values.Select(FormCatalogItem.NormalizeCode).ToArray();
            if (codes.Distinct(StringComparer.Ordinal).Count() != codes.Length) return FormDraftErrors.ConditionInvalid(questionIndex, index);
            // En la comprobación de forma el dominio requiere la forma Guid. Antes de publicar se valida cada código contra su catálogo.
            if (optionIds is not null &&
                (!optionIds.TryGetValue(catalog, out var entries) || codes.Any(code => !entries.ContainsKey(code))))
                return FormDraftErrors.ConditionInvalid(questionIndex, index);
            var options = optionIds?.GetValueOrDefault(catalog);
            mapped.Add(condition with { Values = [.. codes.Select(code => (options?[code] ?? Guid.NewGuid()).ToString("D"))] });
        }

        return Result.Success<IReadOnlyList<FormLogicCondition>?>(mapped);
    }

    private static Result<IReadOnlyList<FormRecipientFilter>?> ReadFilters(IReadOnlyList<FormTemplateAnswerFilter>? input, int questionIndex)
    {
        if (input is null or { Count: 0 }) return Result.Success<IReadOnlyList<FormRecipientFilter>?>(null);
        var filters = new List<FormRecipientFilter>(input.Count);
        for (var index = 0; index < input.Count; index++)
        {
            var filter = input[index];
            if (filter is not { Mode: FormTemplateFilterMode.Answer } || filter.FieldId == Guid.Empty || filter.SourceFieldId == Guid.Empty)
                return FieldErrors.On(FormTemplateErrors.Invalid, $"questions.{questionIndex}.recipientFilters.{index}");
            filters.Add(FormRecipientFilter.Answer(filter.FieldId, filter.SourceFieldId));
        }

        return Result.Success<IReadOnlyList<FormRecipientFilter>?>(filters);
    }

    internal static FormCatalogPresentation? ToPresentation(FormTemplateCatalogPresentation? presentation) =>
        presentation is null ? null : new(presentation.Title, presentation.Description);
}

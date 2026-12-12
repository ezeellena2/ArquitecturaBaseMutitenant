using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Condición del borrador con el identificador de la pregunta que la decide.</summary>
public sealed record FormLogicCondition(Guid FieldId, string Operator, IReadOnlyList<string> Values)
{
    public override string ToString() => nameof(FormLogicCondition);
}

public sealed record FormRowsRange(int MinRows, int MaxRows);

public sealed record FormCalculation(IReadOnlyList<FormFormulaToken> Tokens, string? Currency, int Decimals)
{
    public override string ToString() => nameof(FormCalculation);
}

public sealed record FormDraftLogicIssue(int QuestionIndex, Error Error, int? ConditionIndex = null);

/// <summary>Resuelve las referencias locales de una guarda y valida los vínculos entre las preguntas de un borrador.</summary>
public static class FormDraftLogic
{
    public const int MaxConditions = 10;
    public const int MaxRows = 100;

    internal static Error? Resolve(IReadOnlyList<FormDraftQuestionInput> inputs, List<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, FormDraftQuestion> previous, IReadOnlySet<Guid>? publishedFieldIds)
    {
        var aliases = new Dictionary<Guid, Guid>();
        var choiceAliases = new Dictionary<Guid, Dictionary<Guid, Guid>>();
        for (var index = 0; index < inputs.Count; index++)
        {
            var input = inputs[index];
            var question = questions[index];
            if (input.ClientFieldId is { } alias && (alias == Guid.Empty || input.FieldId is not null || previous.ContainsKey(alias)
                || publishedFieldIds?.Contains(alias) == true || !aliases.TryAdd(alias, question.FieldId)))
                return FormDraftErrors.QuestionInvalid(index);

            var old = previous.GetValueOrDefault(input.FieldId.GetValueOrDefault());
            if (ResolveChoiceAliases(input.Options, question, old, index, choiceAliases) is { } invalidChoice)
                return invalidChoice;
        }

        for (var index = 0; index < questions.Count; index++)
        {
            if (CheckConditionShape(questions[index], index) is { } shapeError) return shapeError;
            if (aliases.Count > 0 || choiceAliases.Count > 0)
                questions[index] = ResolveReferences(questions[index], aliases, choiceAliases);
        }

        foreach (var issue in Validate(questions, publishing: false))
        {
            var index = issue.QuestionIndex;
            if (!previous.TryGetValue(inputs[index].FieldId.GetValueOrDefault(), out var old) || !CanKeep(issue, questions[index], old))
                return issue.Error;
        }

        return null;
    }

    public static IReadOnlyList<FormDraftLogicIssue> FindPublicationIssues(IReadOnlyList<FormDraftQuestion> questions) =>
        [.. Validate(questions, publishing: true)];

    private static Error? ResolveChoiceAliases(IReadOnlyList<FormDraftChoiceInput>? input, FormDraftQuestion question,
        FormDraftQuestion? previous, int index, Dictionary<Guid, Dictionary<Guid, Guid>> choiceAliases)
    {
        if (input is null || !input.Any(choice => choice.ClientChoiceId.HasValue)) return null;
        var aliases = new Dictionary<Guid, Guid>();
        for (var position = 0; position < input.Count; position++)
        {
            var choice = input[position];
            if (choice.ClientChoiceId is not { } alias) continue;
            if (alias == Guid.Empty || choice.ChoiceId.HasValue || previous?.Options.Any(option => option.ChoiceId == alias) == true
                || !aliases.TryAdd(alias, question.Options[position].ChoiceId))
                return FormDraftErrors.QuestionInvalid(index);
        }

        choiceAliases.Add(question.FieldId, aliases);
        return null;
    }

    private static Error? CheckConditionShape(FormDraftQuestion question, int index)
    {
        if (question.VisibleIf is not { } conditions) return null;
        if (conditions.Count > MaxConditions) return FormDraftErrors.ConditionInvalid(index, MaxConditions);
        for (var position = 0; position < conditions.Count; position++)
        {
            var condition = conditions[position];
            if (condition is null || condition.FieldId == Guid.Empty || condition.Values is null
                || condition.Values.Count > FormRecordCondition.MaxValues || condition.Values.Any(value => value is null))
                return FormDraftErrors.ConditionInvalid(index, position);
        }

        return null;
    }

    private static FormDraftQuestion ResolveReferences(FormDraftQuestion question, Dictionary<Guid, Guid> aliases,
        Dictionary<Guid, Dictionary<Guid, Guid>> choiceAliases)
    {
        Guid ResolveField(Guid id) => aliases.GetValueOrDefault(id, id);
        FormLogicCondition ResolveCondition(FormLogicCondition condition)
        {
            var fieldId = ResolveField(condition.FieldId);
            if (!choiceAliases.TryGetValue(fieldId, out var choices)) return condition with { FieldId = fieldId };
            return condition with
            {
                FieldId = fieldId,
                Values = [.. condition.Values.Select(value => FormConditionOperators.TryParseId(value, out var alias)
                    && choices.TryGetValue(alias, out var id) ? id.ToString("D") : value)],
            };
        }

        var calculation = question.Calculation;
        if (calculation?.Tokens is { } tokens)
            calculation = calculation with
            {
                Tokens = [.. tokens.Select(token => token?.FieldId is { } field ? token with { FieldId = ResolveField(field) } : token!)],
            };

        return question with
        {
            RowsOf = question.RowsOf is { } rowsOf ? ResolveField(rowsOf) : null,
            Calculation = calculation,
            VisibleIf = question.VisibleIf is { } conditions ? [.. conditions.Select(ResolveCondition)] : null,
            RecipientFilters = question.RecipientFilters is { } filters ? [.. filters.Select(filter =>
                filter.SourceFieldId is { } source ? filter with { SourceFieldId = ResolveField(source) } : filter)] : null,
        };
    }

    private static IEnumerable<FormDraftLogicIssue> Validate(IReadOnlyList<FormDraftQuestion> questions, bool publishing)
    {
        var sources = questions.Select((question, index) => new QuestionAt(question, index)).ToDictionary(item => item.Question.FieldId);
        var hasBlock = false;
        Guid? currentBlock = null;
        for (var index = 0; index < questions.Count; index++)
        {
            var question = questions[index];
            var rowsError = ValidateRows(question, index, ref hasBlock, ref currentBlock);
            if (rowsError is not null) yield return new FormDraftLogicIssue(index, rowsError);
            if (publishing && question.Type == FormQuestionType.Rows
                && (index + 1 == questions.Count || questions[index + 1].RowsOf != question.FieldId))
                yield return new FormDraftLogicIssue(index, FormDraftErrors.RowsEmpty(index));
            if (!ValidCalculation(question, index, sources, publishing))
                yield return new FormDraftLogicIssue(index, FormDraftErrors.FormulaInvalid(index));
            if (InvalidDependentFilter(question, index, sources) is { } filter)
                yield return new FormDraftLogicIssue(index, FormDraftErrors.DependentListInvalid(index, filter));
            foreach (var issue in ValidateConditions(question, index, sources, publishing))
                yield return issue;
        }
    }

    private static int? InvalidDependentFilter(FormDraftQuestion question, int index, Dictionary<Guid, QuestionAt> sources)
    {
        var filters = question.RecipientFilters ?? [];
        for (var position = 0; position < filters.Count; position++)
        {
            var filter = filters[position];
            if (filter.Mode == FormRecipientFilterMode.Answer && (question.RowsOf.HasValue
                || filter.SourceFieldId is not { } fieldId || fieldId != question.DependsOnFieldId
                || !sources.TryGetValue(fieldId, out var source) || source.Index >= index
                || source.Question is not { Type: FormQuestionType.Choice, RowsOf: null, CatalogId: not null }))
                return position;
        }

        return null;
    }

    private static Error? ValidateRows(FormDraftQuestion question, int index, ref bool hasBlock, ref Guid? currentBlock)
    {
        if (question.Type == FormQuestionType.Rows)
        {
            if (hasBlock || question.RowsOf.HasValue || !ValidRange(question.Rows))
                return FormDraftErrors.RowsInvalid(index);
            hasBlock = true;
            currentBlock = question.FieldId;
            return null;
        }

        if (question.RowsOf is null) currentBlock = null;
        if (question.Rows is not null || (question.RowsOf.HasValue && (question.RowsOf != currentBlock
            || question.Type is FormQuestionType.MultiChoice or FormQuestionType.Photo or FormQuestionType.Document or FormQuestionType.Location
                or FormQuestionType.Email)))
            return FormDraftErrors.RowsInvalid(index);

        return null;
    }

    private static bool ValidRange(FormRowsRange? range) => range is { MinRows: >= 0, MaxRows: >= 1 and <= MaxRows }
        && range.MinRows <= range.MaxRows;

    private static IEnumerable<FormDraftLogicIssue> ValidateConditions(FormDraftQuestion question, int index,
        Dictionary<Guid, QuestionAt> sources, bool publishing)
    {
        if (question.VisibleIf is not { Count: > 0 } conditions) yield break;
        if (question.Type is FormQuestionType.Rows or FormQuestionType.Location || question.RowsOf.HasValue || conditions.Count > MaxConditions)
        {
            yield return new FormDraftLogicIssue(index, FormDraftErrors.ConditionInvalid(index, Math.Min(conditions.Count - 1, MaxConditions)));
            yield break;
        }

        for (var position = 0; position < conditions.Count; position++)
            if (!ValidCondition(conditions[position], index, sources, publishing))
                yield return new FormDraftLogicIssue(index, FormDraftErrors.ConditionInvalid(index, position), position);
    }

    private static bool ValidCondition(FormLogicCondition? condition, int index, Dictionary<Guid, QuestionAt> sources, bool publishing)
    {
        if (condition is null || condition.Values is null
            || !sources.TryGetValue(condition.FieldId, out var source) || source.Index >= index
            || source.Question.RowsOf.HasValue || !SupportsCondition(source.Question.Type, condition.Operator))
            return false;

        var type = source.Question.Type;
        if (!publishing && condition.Values.Count == 0) return true;

        var parsed = FormRecordCondition.Create(0, condition.FieldId, type, condition.Operator, condition.Values);
        return parsed.IsSuccess && (source.Question.CatalogId.HasValue
            || parsed.Value.ChoiceIds.All(id => source.Question.Options.Any(option => option.ChoiceId == id)));

    }

    private static bool SupportsCondition(FormQuestionType type, string @operator) => @operator switch
    {
        FormConditionOperators.Answered or FormConditionOperators.Unanswered =>
            type is not (FormQuestionType.Calculation or FormQuestionType.Rows or FormQuestionType.Location),
        FormConditionOperators.EqualTo when type == FormQuestionType.Email => true,
        FormConditionOperators.EqualTo or FormConditionOperators.GreaterOrEqual or FormConditionOperators.LessOrEqual =>
            type is FormQuestionType.Number or FormQuestionType.Date,
        FormConditionOperators.In => type is FormQuestionType.Choice or FormQuestionType.YesNo,
        FormConditionOperators.AnyOf => type == FormQuestionType.MultiChoice,
        _ => false,
    };

    private static bool ValidCalculation(FormDraftQuestion question, int index, Dictionary<Guid, QuestionAt> sources, bool publishing)
    {
        if (question.Type != FormQuestionType.Calculation) return question.Calculation is null;
        if (question.Required) return false;
        if (question.Calculation is not { Tokens: { } tokens } calculation) return !publishing && question.Calculation is null;

        CurrencyCode? currency = null;
        if (calculation.Currency is { } code)
        {
            var parsed = CurrencyCode.Create(code);
            if (parsed.IsFailure || parsed.Value.Value != code) return false;
            currency = parsed.Value;
        }

        var grammar = publishing ? FormFormula.Create(index, tokens, calculation.Decimals, currency).IsSuccess
            : FormFormula.IsValidDraft(tokens, calculation.Decimals, currency);
        return grammar && ValidFormulaSources(tokens, sources, index, question.RowsOf, calculation.Currency);
    }

    private static bool ValidFormulaSources(IReadOnlyList<FormFormulaToken> tokens, Dictionary<Guid, QuestionAt> sources,
        int index, Guid? scope, string? currency)
    {
        foreach (var token in tokens)
        {
            if (token.FieldId is not { } fieldId) continue;
            if (!sources.TryGetValue(fieldId, out var source) || source.Index >= index || !ValidOperand(token.Kind, source.Question, scope))
                return false;
            if (source.Question.Calculation?.Currency is not { } operandCurrency) continue;
            if (currency is not null && currency != operandCurrency) return false;
            currency = operandCurrency;
        }

        return true;
    }

    private static bool ValidOperand(FormFormulaTokenKind kind, FormDraftQuestion source, Guid? scope) => kind switch
    {
        FormFormulaTokenKind.Question => source.RowsOf == scope && source.Type is FormQuestionType.Number or FormQuestionType.Calculation,
        FormFormulaTokenKind.CatalogField => source.RowsOf == scope && source.Type == FormQuestionType.Choice && source.CatalogId.HasValue,
        FormFormulaTokenKind.RowSum => scope is null && source.RowsOf.HasValue && source.Type is FormQuestionType.Number or FormQuestionType.Calculation,
        _ => false,
    };

    private static bool CanKeep(FormDraftLogicIssue issue, FormDraftQuestion question, FormDraftQuestion old)
    {
        if (issue.ConditionIndex is { } position && old.VisibleIf is { } before)
        {
            var condition = question.VisibleIf![position];
            return before.Any(oldCondition => condition.FieldId == oldCondition.FieldId && condition.Operator == oldCondition.Operator
                && condition.Values.SequenceEqual(oldCondition.Values, StringComparer.Ordinal));
        }

        return issue.Error.Code == FormDraftErrors.FormulaInvalidCode && question.Type == FormQuestionType.Calculation
            && !question.Required && question.Calculation is { Tokens: not null } calculation
            && old.Calculation is { Tokens: not null } previousCalculation
            && calculation.Currency == previousCalculation.Currency && calculation.Decimals == previousCalculation.Decimals
            && calculation.Tokens.SequenceEqual(previousCalculation.Tokens);
    }

    private sealed record QuestionAt(FormDraftQuestion Question, int Index);
}

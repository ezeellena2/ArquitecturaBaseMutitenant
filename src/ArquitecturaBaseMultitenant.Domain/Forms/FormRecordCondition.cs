using System.Globalization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Operadores de condición sobre respuestas de formularios (E15, §Contrato).</summary>
public enum FormRecordConditionOperator
{
    Contains,
    EqualTo,
    GreaterOrEqual,
    LessOrEqual,
    In,
    AnyOf,
    Answered,
    Unanswered,
    NotAsked,
    NotShown,
}

/// <summary>Gramática común de nombres de operadores y parseo de valores elementales de condiciones (E12 C5 y E15).</summary>
public static class FormConditionOperators
{
    public const string Contains = "contains";
    public const string EqualTo = "equals";
    public const string GreaterOrEqual = "gte";
    public const string LessOrEqual = "lte";
    public const string In = "in";
    public const string AnyOf = "anyOf";
    public const string Answered = "answered";
    public const string Unanswered = "unanswered";
    public const string NotAsked = "notAsked";
    public const string NotShown = "notShown";
    public const string HasAny = "hasAny";
    public const string HasNone = "hasNone";
    public const string Is = "is";

    public static bool TryParseBoolean(string? value, out bool parsed)
    {
        if (value == "true")
        {
            parsed = true;
            return true;
        }

        if (value == "false")
        {
            parsed = false;
            return true;
        }

        parsed = false;
        return false;
    }

    public static bool TryParseId(string? value, out Guid id)
    {
        if (Guid.TryParse(value, CultureInfo.InvariantCulture, out id) && id != Guid.Empty)
        {
            return true;
        }

        id = Guid.Empty;
        return false;
    }
}

/// <summary>Entrada sin validar de una condición de respuestas; no vuelca valores privados en <see cref="ToString"/>.</summary>
public sealed record FormRecordConditionInput(Guid? FieldId, string? Operator, IReadOnlyList<string>? Values)
{
    public override string ToString() => nameof(FormRecordConditionInput);
}

/// <summary>Un valor escalar que puede intervenir en una comparación antes de sellar la respuesta.</summary>
public readonly record struct FormRecordConditionValue(string? TextValue = null, decimal? NumberValue = null,
    DateOnly? DateValue = null, bool? BoolValue = null, Guid? ChoiceId = null)
{
    public override string ToString() => nameof(FormRecordConditionValue);
}

/// <summary>
/// Una condición tipada sobre una pregunta para filtrar respuestas (E15, B1), con la gramática de C5 unida con «y».
/// Valida operadores y valores por <see cref="FormQuestionType"/>, rangos no invertidos y la tabla de verdad de
/// <c>answered</c>, <c>unanswered</c> y <c>notAsked</c> (incluyendo <c>0</c> y <c>false</c> como respondidas).
/// </summary>
public sealed class FormRecordCondition
{
    public const int MaxConditions = 20;
    public const int MaxValues = 100;

    private static readonly IReadOnlyList<string> TextOperators =
    [
        FormConditionOperators.Contains,
        FormConditionOperators.EqualTo,
        FormConditionOperators.Answered,
        FormConditionOperators.Unanswered,
        FormConditionOperators.NotAsked,
        FormConditionOperators.NotShown,
    ];

    private static readonly IReadOnlyList<string> RangeOperators =
    [
        FormConditionOperators.EqualTo,
        FormConditionOperators.GreaterOrEqual,
        FormConditionOperators.LessOrEqual,
        FormConditionOperators.Answered,
        FormConditionOperators.Unanswered,
        FormConditionOperators.NotAsked,
        FormConditionOperators.NotShown,
    ];

    private static readonly IReadOnlyList<string> InOperators =
    [
        FormConditionOperators.In,
        FormConditionOperators.Answered,
        FormConditionOperators.Unanswered,
        FormConditionOperators.NotAsked,
        FormConditionOperators.NotShown,
    ];

    private static readonly IReadOnlyList<string> AnyOfOperators =
    [
        FormConditionOperators.AnyOf,
        FormConditionOperators.Answered,
        FormConditionOperators.Unanswered,
        FormConditionOperators.NotAsked,
        FormConditionOperators.NotShown,
    ];

    private static readonly IReadOnlyList<string> PresenceOperators =
    [
        FormConditionOperators.Answered,
        FormConditionOperators.Unanswered,
        FormConditionOperators.NotAsked,
        FormConditionOperators.NotShown,
    ];

    private FormRecordCondition() { }

    public Guid FieldId { get; private init; }
    public FormQuestionType QuestionType { get; private init; }
    public FormRecordConditionOperator Operator { get; private init; }
    public string OperatorText { get; private init; } = string.Empty;
    public string? TextValue { get; private init; }
    public decimal? NumberValue { get; private init; }
    public DateOnly? DateValue { get; private init; }
    public IReadOnlyList<bool> BoolValues { get; private init; } = [];
    public IReadOnlyList<Guid> ChoiceIds { get; private init; } = [];

    public static IReadOnlyList<string> OperatorsOf(FormQuestionType questionType) => questionType switch
    {
        FormQuestionType.ShortText or FormQuestionType.LongText or FormQuestionType.Email => TextOperators,
        FormQuestionType.Number or FormQuestionType.Calculation or FormQuestionType.Date => RangeOperators,
        FormQuestionType.YesNo or FormQuestionType.Choice => InOperators,
        FormQuestionType.MultiChoice => AnyOfOperators,
        FormQuestionType.Photo or FormQuestionType.Document => PresenceOperators,
        FormQuestionType.Location or FormQuestionType.Rows =>
            [FormConditionOperators.Answered, FormConditionOperators.Unanswered, FormConditionOperators.NotAsked],
        _ => [],
    };

    public static Result<FormRecordCondition> Create(
        int index,
        Guid fieldId,
        FormQuestionType questionType,
        string? @operator,
        IReadOnlyList<string>? values)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (fieldId == Guid.Empty || string.IsNullOrWhiteSpace(@operator))
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        var allowed = OperatorsOf(questionType);
        if (allowed.Count == 0 || !allowed.Contains(@operator, StringComparer.Ordinal) || !TryParseOperator(@operator, out var parsedOperator))
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        var rawValues = values ?? [];
        if (IsPresenceOperator(parsedOperator))
        {
            return rawValues.Count == 0
                ? new FormRecordCondition
                {
                    FieldId = fieldId,
                    QuestionType = questionType,
                    Operator = parsedOperator,
                    OperatorText = @operator,
                }
                : FormRecordFilterErrors.Invalid(index);
        }

        return questionType switch
        {
            FormQuestionType.ShortText or FormQuestionType.LongText or FormQuestionType.Email =>
                CreateText(index, fieldId, questionType, parsedOperator, @operator, rawValues),
            FormQuestionType.Number or FormQuestionType.Calculation => CreateNumber(index, fieldId, questionType, parsedOperator, @operator, rawValues),
            FormQuestionType.Date => CreateDate(index, fieldId, parsedOperator, @operator, rawValues),
            FormQuestionType.YesNo => CreateYesNo(index, fieldId, parsedOperator, @operator, rawValues),
            FormQuestionType.Choice or FormQuestionType.MultiChoice => CreateChoices(index, fieldId, questionType, parsedOperator, @operator, rawValues),
            _ => FormRecordFilterErrors.Invalid(index),
        };
    }

    public static Result<IReadOnlyList<FormRecordCondition>> CreateMany(
        IReadOnlyList<FormRecordConditionInput?>? inputs,
        Func<Guid, FormQuestionType?> questionTypeOf)
    {
        ArgumentNullException.ThrowIfNull(questionTypeOf);
        if (inputs is null || inputs.Count == 0)
        {
            return Result.Success<IReadOnlyList<FormRecordCondition>>([]);
        }

        if (inputs.Count > MaxConditions)
        {
            return FormRecordFilterErrors.FieldInvalid("conditions");
        }

        var built = new List<FormRecordCondition>(inputs.Count);
        var numberBounds = new Dictionary<Guid, (decimal? Lower, decimal? Upper)>();
        var dateBounds = new Dictionary<Guid, (DateOnly? Lower, DateOnly? Upper)>();

        for (var index = 0; index < inputs.Count; index++)
        {
            var input = inputs[index];
            if (input?.FieldId is not { } fieldId || fieldId == Guid.Empty || questionTypeOf(fieldId) is not { } questionType)
            {
                return FormRecordFilterErrors.Invalid(index);
            }

            var created = Create(index, fieldId, questionType, input.Operator, input.Values);
            if (created.IsFailure)
            {
                return created.Error;
            }

            var condition = created.Value;
            if (!TryTrackBounds(condition, numberBounds, dateBounds))
            {
                return FormRecordFilterErrors.Invalid(index);
            }

            built.Add(condition);
        }

        return built;
    }

    public bool Matches(bool askedInVersion, IReadOnlyList<FormRecordValue> values, IReadOnlyList<FormRecordFile>? files = null)
        => FormConditionEvaluator.Matches(this, askedInVersion, wasHidden: false, values, files);

    public override string ToString() => nameof(FormRecordCondition);

    internal bool MatchesRow(FormRecordValue row) =>
        MatchesValue(new FormRecordConditionValue(row.TextValue, row.NumberValue, row.DateValue, row.BoolValue, row.ChoiceId));

    public bool MatchesValue(FormRecordConditionValue row) => Operator switch
    {
        FormRecordConditionOperator.Contains => row.TextValue is not null
            && IdentifierNormalizer.FoldDiacritics(row.TextValue)
                .Contains(IdentifierNormalizer.FoldDiacritics(TextValue), StringComparison.Ordinal),
        FormRecordConditionOperator.EqualTo => QuestionType switch
        {
            FormQuestionType.ShortText or FormQuestionType.LongText => row.TextValue is not null
                && IdentifierNormalizer.FoldDiacritics(row.TextValue) == IdentifierNormalizer.FoldDiacritics(TextValue),
            FormQuestionType.Email => string.Equals(row.TextValue, TextValue, StringComparison.Ordinal),
            FormQuestionType.Number or FormQuestionType.Calculation => row.NumberValue == NumberValue,
            FormQuestionType.Date => row.DateValue == DateValue,
            _ => false,
        },
        FormRecordConditionOperator.GreaterOrEqual => QuestionType switch
        {
            FormQuestionType.Number or FormQuestionType.Calculation => row.NumberValue >= NumberValue,
            FormQuestionType.Date => row.DateValue >= DateValue,
            _ => false,
        },
        FormRecordConditionOperator.LessOrEqual => QuestionType switch
        {
            FormQuestionType.Number or FormQuestionType.Calculation => row.NumberValue <= NumberValue,
            FormQuestionType.Date => row.DateValue <= DateValue,
            _ => false,
        },
        FormRecordConditionOperator.In => QuestionType switch
        {
            FormQuestionType.YesNo => row.BoolValue is { } boolean && BoolValues.Contains(boolean),
            FormQuestionType.Choice => row.ChoiceId is { } choiceId && ChoiceIds.Contains(choiceId),
            _ => false,
        },
        FormRecordConditionOperator.AnyOf => row.ChoiceId is { } choiceId && ChoiceIds.Contains(choiceId),
        _ => false,
    };

    private static Result<FormRecordCondition> CreateText(
        int index,
        Guid fieldId,
        FormQuestionType questionType,
        FormRecordConditionOperator parsedOperator,
        string operatorText,
        IReadOnlyList<string> values)
    {
        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0]) || values[0].Contains('\0', StringComparison.Ordinal))
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        var clean = values[0].Trim();
        if (questionType == FormQuestionType.Email && parsedOperator == FormRecordConditionOperator.EqualTo)
        {
            var email = Email.Create(clean);
            if (email.IsFailure) return FormRecordFilterErrors.Invalid(index);
            clean = email.Value.Value;
        }
        if (clean.Length == 0 || clean.Length > FormsTextLimits.RecordTextValue)
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        return new FormRecordCondition
        {
            FieldId = fieldId,
            QuestionType = questionType,
            Operator = parsedOperator,
            OperatorText = operatorText,
            TextValue = clean,
        };
    }

    private static Result<FormRecordCondition> CreateNumber(
        int index,
        Guid fieldId,
        FormQuestionType questionType,
        FormRecordConditionOperator parsedOperator,
        string operatorText,
        IReadOnlyList<string> values)
    {
        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0])
            || !FormCatalogValueText.TryParseNumber(values[0], wholeNumber: false, out var number))
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        return new FormRecordCondition
        {
            FieldId = fieldId,
            QuestionType = questionType,
            Operator = parsedOperator,
            OperatorText = operatorText,
            NumberValue = number,
        };
    }

    private static Result<FormRecordCondition> CreateDate(
        int index,
        Guid fieldId,
        FormRecordConditionOperator parsedOperator,
        string operatorText,
        IReadOnlyList<string> values)
    {
        if (values.Count != 1 || string.IsNullOrWhiteSpace(values[0])
            || !FormCatalogValueText.TryParseDate(values[0], out var date))
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        return new FormRecordCondition
        {
            FieldId = fieldId,
            QuestionType = FormQuestionType.Date,
            Operator = parsedOperator,
            OperatorText = operatorText,
            DateValue = date,
        };
    }

    private static Result<FormRecordCondition> CreateYesNo(
        int index,
        Guid fieldId,
        FormRecordConditionOperator parsedOperator,
        string operatorText,
        IReadOnlyList<string> values)
    {
        if (values.Count is 0 or > MaxValues)
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        var bools = new List<bool>(2);
        foreach (var raw in values)
        {
            if (!FormConditionOperators.TryParseBoolean(raw, out var parsed))
            {
                return FormRecordFilterErrors.Invalid(index);
            }

            if (!bools.Contains(parsed))
            {
                bools.Add(parsed);
            }
        }

        return new FormRecordCondition
        {
            FieldId = fieldId,
            QuestionType = FormQuestionType.YesNo,
            Operator = parsedOperator,
            OperatorText = operatorText,
            BoolValues = bools,
        };
    }

    private static Result<FormRecordCondition> CreateChoices(
        int index,
        Guid fieldId,
        FormQuestionType questionType,
        FormRecordConditionOperator parsedOperator,
        string operatorText,
        IReadOnlyList<string> values)
    {
        if (values.Count is 0 or > MaxValues)
        {
            return FormRecordFilterErrors.Invalid(index);
        }

        var seen = new HashSet<Guid>();
        var choiceIds = new List<Guid>(values.Count);
        foreach (var raw in values)
        {
            if (!FormConditionOperators.TryParseId(raw, out var id))
            {
                return FormRecordFilterErrors.Invalid(index);
            }

            if (seen.Add(id))
            {
                choiceIds.Add(id);
            }
        }

        return new FormRecordCondition
        {
            FieldId = fieldId,
            QuestionType = questionType,
            Operator = parsedOperator,
            OperatorText = operatorText,
            ChoiceIds = choiceIds,
        };
    }

    private static bool TryTrackBounds(
        FormRecordCondition condition,
        Dictionary<Guid, (decimal? Lower, decimal? Upper)> numberBounds,
        Dictionary<Guid, (DateOnly? Lower, DateOnly? Upper)> dateBounds)
    {
        if (condition.QuestionType is FormQuestionType.Number or FormQuestionType.Calculation
            && condition.Operator is FormRecordConditionOperator.GreaterOrEqual or FormRecordConditionOperator.LessOrEqual)
        {
            numberBounds.TryGetValue(condition.FieldId, out var current);
            var lower = condition.Operator == FormRecordConditionOperator.GreaterOrEqual
                ? current.Lower is { } existingLower ? Math.Max(existingLower, condition.NumberValue!.Value) : condition.NumberValue
                : current.Lower;
            var upper = condition.Operator == FormRecordConditionOperator.LessOrEqual
                ? current.Upper is { } existingUpper ? Math.Min(existingUpper, condition.NumberValue!.Value) : condition.NumberValue
                : current.Upper;
            if (lower is { } l && upper is { } u && l > u) return false;
            numberBounds[condition.FieldId] = (lower, upper);
        }
        else if (condition.QuestionType == FormQuestionType.Date
            && condition.Operator is FormRecordConditionOperator.GreaterOrEqual or FormRecordConditionOperator.LessOrEqual)
        {
            dateBounds.TryGetValue(condition.FieldId, out var current);
            var lower = condition.Operator == FormRecordConditionOperator.GreaterOrEqual
                ? current.Lower is { } existingLower && existingLower > condition.DateValue!.Value ? existingLower : condition.DateValue
                : current.Lower;
            var upper = condition.Operator == FormRecordConditionOperator.LessOrEqual
                ? current.Upper is { } existingUpper && existingUpper < condition.DateValue!.Value ? existingUpper : condition.DateValue
                : current.Upper;
            if (lower is { } l && upper is { } u && l > u) return false;
            dateBounds[condition.FieldId] = (lower, upper);
        }

        return true;
    }

    private static bool IsPresenceOperator(FormRecordConditionOperator @operator) =>
        @operator is FormRecordConditionOperator.Answered
            or FormRecordConditionOperator.Unanswered
            or FormRecordConditionOperator.NotAsked
            or FormRecordConditionOperator.NotShown;

    private static bool TryParseOperator(string value, out FormRecordConditionOperator parsed)
    {
        switch (value)
        {
            case FormConditionOperators.Contains:
                parsed = FormRecordConditionOperator.Contains;
                return true;
            case FormConditionOperators.EqualTo:
                parsed = FormRecordConditionOperator.EqualTo;
                return true;
            case FormConditionOperators.GreaterOrEqual:
                parsed = FormRecordConditionOperator.GreaterOrEqual;
                return true;
            case FormConditionOperators.LessOrEqual:
                parsed = FormRecordConditionOperator.LessOrEqual;
                return true;
            case FormConditionOperators.In:
                parsed = FormRecordConditionOperator.In;
                return true;
            case FormConditionOperators.AnyOf:
                parsed = FormRecordConditionOperator.AnyOf;
                return true;
            case FormConditionOperators.Answered:
                parsed = FormRecordConditionOperator.Answered;
                return true;
            case FormConditionOperators.Unanswered:
                parsed = FormRecordConditionOperator.Unanswered;
                return true;
            case FormConditionOperators.NotAsked:
                parsed = FormRecordConditionOperator.NotAsked;
                return true;
            case FormConditionOperators.NotShown:
                parsed = FormRecordConditionOperator.NotShown;
                return true;
            default:
                parsed = default;
                return false;
        }
    }
}

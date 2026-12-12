using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormRecordConditionTests
{
    private static readonly Guid RecordId = Guid.CreateVersion7();
    private static readonly Guid FieldA = Guid.CreateVersion7();
    private static readonly Guid FieldB = Guid.CreateVersion7();
    private static readonly Guid OptionOne = Guid.CreateVersion7();
    private static readonly Guid OptionTwo = Guid.CreateVersion7();
    private static readonly Guid OptionThree = Guid.CreateVersion7();

    [Fact]
    public void Each_question_type_exposes_only_its_allowed_operators()
    {
        Assert.Equal(["contains", "equals", "answered", "unanswered", "notAsked", "notShown"],
            FormRecordCondition.OperatorsOf(FormQuestionType.ShortText));
        Assert.Equal(["contains", "equals", "answered", "unanswered", "notAsked", "notShown"],
            FormRecordCondition.OperatorsOf(FormQuestionType.LongText));
        Assert.Equal(["equals", "gte", "lte", "answered", "unanswered", "notAsked", "notShown"],
            FormRecordCondition.OperatorsOf(FormQuestionType.Number));
        Assert.Equal(FormRecordCondition.OperatorsOf(FormQuestionType.Number),
            FormRecordCondition.OperatorsOf(FormQuestionType.Calculation));
        Assert.Equal(["equals", "gte", "lte", "answered", "unanswered", "notAsked", "notShown"],
            FormRecordCondition.OperatorsOf(FormQuestionType.Date));
        Assert.Equal(["in", "answered", "unanswered", "notAsked", "notShown"],
            FormRecordCondition.OperatorsOf(FormQuestionType.YesNo));
        Assert.Equal(["in", "answered", "unanswered", "notAsked", "notShown"],
            FormRecordCondition.OperatorsOf(FormQuestionType.Choice));
        Assert.Equal(["anyOf", "answered", "unanswered", "notAsked", "notShown"],
            FormRecordCondition.OperatorsOf(FormQuestionType.MultiChoice));
        Assert.Equal(["answered", "unanswered", "notAsked", "notShown"], FormRecordCondition.OperatorsOf(FormQuestionType.Photo));
        Assert.Equal(["answered", "unanswered", "notAsked", "notShown"], FormRecordCondition.OperatorsOf(FormQuestionType.Document));
        Assert.Equal(["answered", "unanswered", "notAsked"], FormRecordCondition.OperatorsOf(FormQuestionType.Rows));
        Assert.Equal(["answered", "unanswered", "notAsked"], FormRecordCondition.OperatorsOf(FormQuestionType.Location));
        Assert.Empty(FormRecordCondition.OperatorsOf((FormQuestionType)999));
    }

    [Fact]
    public void Calculations_compare_as_numbers_and_not_shown_distinguishes_absent_and_empty_questions()
    {
        var limit = FormRecordCondition.Create(0, FieldA, FormQuestionType.Calculation, "gte", ["2.5"]).Value;
        Assert.True(limit.Matches(true, [FormRecordValue.ForCalculation(RecordId, FieldA, 12m)]));
        Assert.False(limit.Matches(true, [FormRecordValue.ForCalculation(RecordId, FieldA, 1.5m)]));
        var hidden = FormRecordCondition.Create(0, FieldB, FormQuestionType.LongText, "notShown", []).Value;
        Assert.True(FormConditionEvaluator.Matches(hidden, askedInVersion: true, wasHidden: true, []));
        Assert.False(FormConditionEvaluator.Matches(hidden, askedInVersion: true, wasHidden: false, []));
        Assert.False(FormConditionEvaluator.Matches(hidden, askedInVersion: false, wasHidden: true, []));
    }

    [Theory]
    [InlineData(FormQuestionType.Photo)]
    [InlineData(FormQuestionType.Document)]
    public void File_presence_requires_an_attachment_for_the_question_in_its_version(FormQuestionType type)
    {
        var answered = FormRecordCondition.Create(0, FieldA, type, "answered", null).Value;
        var unanswered = FormRecordCondition.Create(0, FieldA, type, "unanswered", null).Value;
        var notAsked = FormRecordCondition.Create(0, FieldA, type, "notAsked", null).Value;
        var attachment = FormRecordFile.Create(RecordId, FieldA, 0, OptionOne);
        var other = FormRecordFile.Create(RecordId, FieldB, 0, OptionTwo);

        Assert.True(answered.Matches(askedInVersion: true, [], [attachment, other]));
        Assert.False(answered.Matches(askedInVersion: true, [], [other]));
        Assert.False(answered.Matches(askedInVersion: false, [], [attachment]));
        Assert.True(unanswered.Matches(askedInVersion: true, [], [other]));
        Assert.True(unanswered.Matches(askedInVersion: false, [], [attachment]));
        Assert.False(unanswered.Matches(askedInVersion: true, [], [attachment]));
        Assert.True(notAsked.Matches(askedInVersion: false, [], []));
        Assert.False(notAsked.Matches(askedInVersion: true, [], []));
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, type, "contains", ["archivo"]), "conditions.0");
    }

    [Theory]
    [InlineData(FormQuestionType.ShortText, "gte", "abc")]
    [InlineData(FormQuestionType.LongText, "in", "abc")]
    [InlineData(FormQuestionType.Number, "contains", "10")]
    [InlineData(FormQuestionType.Number, "in", "10")]
    [InlineData(FormQuestionType.Date, "contains", "2026-05-01")]
    [InlineData(FormQuestionType.YesNo, "equals", "true")]
    [InlineData(FormQuestionType.YesNo, "anyOf", "true")]
    [InlineData(FormQuestionType.YesNo, "is", "true")]
    [InlineData(FormQuestionType.Choice, "anyOf", "01960000-0000-7000-8000-000000000001")]
    [InlineData(FormQuestionType.Choice, "equals", "01960000-0000-7000-8000-000000000001")]
    [InlineData(FormQuestionType.MultiChoice, "in", "01960000-0000-7000-8000-000000000001")]
    [InlineData(FormQuestionType.ShortText, "CONTAINS", "abc")]
    public void Disallowed_or_unknown_operator_for_question_type_marks_its_condition_index(
        FormQuestionType type, string op, string value)
    {
        var result = FormRecordCondition.Create(3, FieldA, type, op, [value]);

        AssertInvalidAt(result, "conditions.3");
    }

    [Theory]
    [InlineData(FormQuestionType.ShortText)]
    [InlineData(FormQuestionType.LongText)]
    public void Text_operators_fold_case_and_diacritics_and_reject_empty_null_char_or_oversized_values(FormQuestionType type)
    {
        var contains = FormRecordCondition.Create(0, FieldA, type, "contains", ["Ríos"]).Value;
        var equals = FormRecordCondition.Create(1, FieldA, type, "equals", ["aceros rosario"]).Value;

        var row = FormRecordValue.ForText(RecordId, FieldA, type, "Aceros Rosario — Sucursal RIOS");
        var exactRow = FormRecordValue.ForText(RecordId, FieldA, type, "Áceros Rosário");

        Assert.True(contains.Matches(askedInVersion: true, [row]));
        Assert.False(equals.Matches(askedInVersion: true, [row]));
        Assert.True(equals.Matches(askedInVersion: true, [exactRow]));

        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, type, "contains", []), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, type, "contains", ["a", "b"]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, type, "equals", [""]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, type, "equals", ["   "]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, type, "contains", ["ab\0cd"]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, type, "contains", [new string('x', FormsTextLimits.RecordTextValue + 1)]),
            "conditions.0");
    }

    [Fact]
    public void Number_operators_distinguish_zero_from_unanswered_and_enforce_numeric_28_10_bounds()
    {
        var equalsZero = FormRecordCondition.Create(0, FieldA, FormQuestionType.Number, "equals", ["0"]).Value;
        var gteNegative = FormRecordCondition.Create(1, FieldA, FormQuestionType.Number, "gte", ["-12.50"]).Value;
        var lteMax = FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "lte", ["999999999999999999.9999999999"]).Value;

        var zeroRow = FormRecordValue.ForNumber(RecordId, FieldA, 0m);
        var negativeRow = FormRecordValue.ForNumber(RecordId, FieldA, -12.5m);
        var lowerRow = FormRecordValue.ForNumber(RecordId, FieldA, -20m);

        Assert.Equal(0m, equalsZero.NumberValue);
        Assert.True(equalsZero.Matches(askedInVersion: true, [zeroRow]));
        Assert.False(equalsZero.Matches(askedInVersion: true, []));
        Assert.False(equalsZero.Matches(askedInVersion: false, []));
        Assert.True(gteNegative.Matches(askedInVersion: true, [negativeRow]));
        Assert.False(gteNegative.Matches(askedInVersion: true, [lowerRow]));
        Assert.True(lteMax.Matches(askedInVersion: true, [zeroRow]));

        AssertInvalidAt(FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "equals", []), "conditions.2");
        AssertInvalidAt(FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "equals", ["1", "2"]), "conditions.2");
        AssertInvalidAt(FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "equals", ["12,5"]), "conditions.2");
        AssertInvalidAt(FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "equals", ["1e5"]), "conditions.2");
        AssertInvalidAt(FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "gte", ["1234567890123456789"]), "conditions.2");
        AssertInvalidAt(FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "lte", ["0.12345678901"]), "conditions.2");
    }

    [Fact]
    public void Date_operators_parse_iso_dates_and_reject_impossible_or_ambiguous_dates()
    {
        var eq = FormRecordCondition.Create(0, FieldA, FormQuestionType.Date, "equals", ["2024-02-29"]).Value;
        var gte = FormRecordCondition.Create(1, FieldA, FormQuestionType.Date, "gte", ["2026-05-10"]).Value;
        var lte = FormRecordCondition.Create(2, FieldA, FormQuestionType.Date, "lte", ["2026-05-20"]).Value;

        var leapRow = FormRecordValue.ForDate(RecordId, FieldA, new DateOnly(2024, 2, 29));
        var midRow = FormRecordValue.ForDate(RecordId, FieldA, new DateOnly(2026, 5, 15));

        Assert.True(eq.Matches(askedInVersion: true, [leapRow]));
        Assert.True(gte.Matches(askedInVersion: true, [midRow]));
        Assert.True(lte.Matches(askedInVersion: true, [midRow]));
        Assert.False(gte.Matches(askedInVersion: true, [leapRow]));

        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, FormQuestionType.Date, "equals", ["2026-02-29"]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, FormQuestionType.Date, "equals", ["10/05/2026"]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, FormQuestionType.Date, "gte", ["2026-5-1"]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, FormQuestionType.Date, "lte", []), "conditions.0");
    }

    [Fact]
    public void YesNo_in_operator_distinguishes_false_from_unanswered_and_rejects_non_boolean_literals()
    {
        var onlyFalse = FormRecordCondition.Create(0, FieldA, FormQuestionType.YesNo, "in", ["false"]).Value;
        var both = FormRecordCondition.Create(1, FieldA, FormQuestionType.YesNo, "in", ["true", "false", "false"]).Value;

        var falseRow = FormRecordValue.ForYesNo(RecordId, FieldA, false);
        var trueRow = FormRecordValue.ForYesNo(RecordId, FieldA, true);

        Assert.Equal([false], onlyFalse.BoolValues);
        Assert.Equal([true, false], both.BoolValues);
        Assert.True(onlyFalse.Matches(askedInVersion: true, [falseRow]));
        Assert.False(onlyFalse.Matches(askedInVersion: true, [trueRow]));
        Assert.False(onlyFalse.Matches(askedInVersion: true, []));
        Assert.False(onlyFalse.Matches(askedInVersion: false, []));

        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, FormQuestionType.YesNo, "in", []), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, FormQuestionType.YesNo, "in", ["False"]), "conditions.0");
        AssertInvalidAt(FormRecordCondition.Create(0, FieldA, FormQuestionType.YesNo, "in", ["0"]), "conditions.0");
    }

    [Fact]
    public void Choice_in_and_MultiChoice_anyOf_match_choice_ids_and_enforce_value_limits()
    {
        var singleChoice = FormRecordCondition.Create(0, FieldA, FormQuestionType.Choice, "in",
            [OptionOne.ToString("D"), OptionTwo.ToString("D"), OptionOne.ToString("D")]).Value;
        var multiChoice = FormRecordCondition.Create(1, FieldB, FormQuestionType.MultiChoice, "anyOf",
            [OptionTwo.ToString("D"), OptionThree.ToString("D")]).Value;

        var singleRow = FormRecordValue.ForChoice(RecordId, FieldA, FormQuestionType.Choice, 0, OptionOne, "Opción 1");
        var multiRows = new[]
        {
            FormRecordValue.ForChoice(RecordId, FieldB, FormQuestionType.MultiChoice, 0, OptionOne, "Opción 1"),
            FormRecordValue.ForChoice(RecordId, FieldB, FormQuestionType.MultiChoice, 1, OptionThree, "Opción 3"),
        };

        Assert.Equal([OptionOne, OptionTwo], singleChoice.ChoiceIds);
        Assert.True(singleChoice.Matches(askedInVersion: true, [singleRow]));
        Assert.True(multiChoice.Matches(askedInVersion: true, multiRows));
        Assert.False(FormRecordCondition.Create(0, FieldB, FormQuestionType.MultiChoice, "anyOf", [OptionTwo.ToString("D")]).Value
            .Matches(askedInVersion: true, multiRows));

        var maxAllowed = Enumerable.Range(0, FormRecordCondition.MaxValues).Select(_ => Guid.CreateVersion7().ToString("D")).ToArray();
        var oneOver = maxAllowed.Append(Guid.CreateVersion7().ToString("D")).ToArray();
        Assert.True(FormRecordCondition.Create(0, FieldA, FormQuestionType.Choice, "in", maxAllowed).IsSuccess);
        AssertInvalidAt(FormRecordCondition.Create(4, FieldA, FormQuestionType.Choice, "in", oneOver), "conditions.4");
        AssertInvalidAt(FormRecordCondition.Create(4, FieldA, FormQuestionType.Choice, "in", [Guid.Empty.ToString("D")]), "conditions.4");
        AssertInvalidAt(FormRecordCondition.Create(4, FieldB, FormQuestionType.MultiChoice, "anyOf", ["not-a-guid"]), "conditions.4");
        AssertInvalidAt(FormRecordCondition.Create(4, FieldB, FormQuestionType.MultiChoice, "anyOf", [null!]), "conditions.4");
    }

    [Fact]
    public void Presence_operators_require_empty_values_and_follow_the_three_state_truth_table_including_zero_and_false()
    {
        var answered = FormRecordCondition.Create(0, FieldA, FormQuestionType.Number, "answered", []).Value;
        var unanswered = FormRecordCondition.Create(1, FieldA, FormQuestionType.Number, "unanswered", null).Value;
        var notAsked = FormRecordCondition.Create(2, FieldA, FormQuestionType.Number, "notAsked", []).Value;

        var zeroRow = FormRecordValue.ForNumber(RecordId, FieldA, 0m);
        var falseRow = FormRecordValue.ForYesNo(RecordId, FieldB, false);
        var boolAnswered = FormRecordCondition.Create(0, FieldB, FormQuestionType.YesNo, "answered", []).Value;
        var boolUnanswered = FormRecordCondition.Create(0, FieldB, FormQuestionType.YesNo, "unanswered", []).Value;

        // 1. Pregunta que no existía en la versión: unanswered = true, notAsked = true, answered = false.
        Assert.False(answered.Matches(askedInVersion: false, []));
        Assert.True(unanswered.Matches(askedInVersion: false, []));
        Assert.True(notAsked.Matches(askedInVersion: false, []));

        // 2. Opcional vacía en la versión: unanswered = true, notAsked = false, answered = false.
        Assert.False(answered.Matches(askedInVersion: true, []));
        Assert.True(unanswered.Matches(askedInVersion: true, []));
        Assert.False(notAsked.Matches(askedInVersion: true, []));

        // 3. Respondida con 0 o false: answered = true, unanswered = false, notAsked = false.
        Assert.True(answered.Matches(askedInVersion: true, [zeroRow]));
        Assert.False(unanswered.Matches(askedInVersion: true, [zeroRow]));
        Assert.False(notAsked.Matches(askedInVersion: true, [zeroRow]));
        Assert.True(boolAnswered.Matches(askedInVersion: true, [falseRow]));
        Assert.False(boolUnanswered.Matches(askedInVersion: true, [falseRow]));

        AssertInvalidAt(FormRecordCondition.Create(1, FieldA, FormQuestionType.Number, "answered", ["0"]), "conditions.1");
        AssertInvalidAt(FormRecordCondition.Create(1, FieldA, FormQuestionType.Date, "unanswered", ["2026-01-01"]), "conditions.1");
        AssertInvalidAt(FormRecordCondition.Create(1, FieldA, FormQuestionType.ShortText, "notAsked", ["x"]), "conditions.1");
    }

    [Fact]
    public void CreateMany_enforces_condition_count_unknown_fields_and_non_inverted_ranges()
    {
        FormQuestionType? Resolve(Guid id) =>
            id == FieldA ? FormQuestionType.Number
            : id == FieldB ? FormQuestionType.Date
            : null;

        // Igualdad en los bordes (0..0 y misma fecha) es válida.
        var exactZero = FormRecordCondition.CreateMany(
        [
            new FormRecordConditionInput(FieldA, "gte", ["0"]),
            new FormRecordConditionInput(FieldA, "lte", ["0"]),
            new FormRecordConditionInput(FieldB, "gte", ["2026-05-10"]),
            new FormRecordConditionInput(FieldB, "lte", ["2026-05-10"]),
        ], Resolve);
        Assert.True(exactZero.IsSuccess);
        Assert.Equal(4, exactZero.Value.Count);

        // Rango numérico invertido marca la condición que lo invierte.
        var invertedNumber = FormRecordCondition.CreateMany(
        [
            new FormRecordConditionInput(FieldA, "gte", ["100"]),
            new FormRecordConditionInput(FieldA, "lte", ["50"]),
        ], Resolve);
        AssertInvalidAt(invertedNumber, "conditions.1");

        // Rango de fechas invertido (lte primero, gte mayor después) marca la segunda condición.
        var invertedDate = FormRecordCondition.CreateMany(
        [
            new FormRecordConditionInput(FieldB, "lte", ["2026-05-01"]),
            new FormRecordConditionInput(FieldB, "gte", ["2026-05-10"]),
        ], Resolve);
        AssertInvalidAt(invertedDate, "conditions.1");

        // Pregunta inexistente en el formulario.
        var unknownField = FormRecordCondition.CreateMany(
        [
            new FormRecordConditionInput(Guid.CreateVersion7(), "answered", []),
        ], Resolve);
        AssertInvalidAt(unknownField, "conditions.0");

        // Más de 20 condiciones rechaza en el campo conditions.
        var tooMany = Enumerable.Range(0, FormRecordCondition.MaxConditions + 1)
            .Select(_ => new FormRecordConditionInput(FieldA, "answered", []))
            .ToArray();
        AssertInvalidAt(FormRecordCondition.CreateMany(tooMany, Resolve), "conditions");
    }

    [Fact]
    public void Condition_types_and_errors_keep_expected_metadata_and_never_dump_private_values()
    {
        var input = new FormRecordConditionInput(FieldA, "contains", ["dato-privado"]);
        Assert.Equal(nameof(FormRecordConditionInput), input.ToString());

        var created = FormRecordCondition.Create(0, FieldA, FormQuestionType.ShortText, "contains", ["dato-privado"]);
        Assert.True(created.IsSuccess);
        Assert.Equal(nameof(FormRecordCondition), created.Value.ToString());

        var throttled = FormRecordExportErrors.TooManyAtOnce(17);
        Assert.Equal(ErrorType.TooManyRequests, throttled.Type);
        Assert.Equal(17, throttled.Metadata!["retryAfter"]);
        Assert.Equal(ErrorType.NotFound, FormRecordErrors.NotFound.Type);
        Assert.Equal(["sort"], Assert.IsType<ValidationError>(FormRecordFilterErrors.FieldInvalid("sort")).Errors.Keys);
        Assert.Equal(["countBy"], Assert.IsType<ValidationError>(FormDashboardErrors.SettingsInvalid("countBy")).Errors.Keys);
    }

    private static void AssertInvalidAt<T>(Result<T> result, string expectedField)
    {
        Assert.True(result.IsFailure);
        Assert.Equal(FormRecordFilterErrors.InvalidCode, result.Error.Code);
        Assert.Equal([expectedField], Assert.IsType<ValidationError>(result.Error).Errors.Keys);
    }
}

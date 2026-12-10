using System.Globalization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormFormulaTests
{
    private static readonly Guid QuestionId = Guid.CreateVersion7();
    private static readonly Guid CatalogQuestionId = Guid.CreateVersion7();
    private static readonly Guid CatalogFieldId = Guid.CreateVersion7();
    private static readonly Guid RowQuestionId = Guid.CreateVersion7();

    [Fact]
    public void Formula_evaluates_precedence_parentheses_and_left_associativity()
    {
        var precedence = Create([Number(2), Op(FormFormulaOperator.Add), Number(3), Op(FormFormulaOperator.Multiply), Number(4)]);
        var grouped = Create([new(FormFormulaTokenKind.Open), Number(2), Op(FormFormulaOperator.Add), Number(3),
            new(FormFormulaTokenKind.Close), Op(FormFormulaOperator.Multiply), Number(4)]);
        var assoc = Create([Number(12), Op(FormFormulaOperator.Divide), Number(6), Op(FormFormulaOperator.Divide), Number(2),
            Op(FormFormulaOperator.Subtract), Number(8), Op(FormFormulaOperator.Subtract), Number(1)]);

        Assert.Equal(14m, Evaluate(precedence));
        Assert.Equal(20m, Evaluate(grouped));
        Assert.Equal(-8m, Evaluate(assoc));
    }

    [Fact]
    public void Formula_rejects_empty_malformed_and_ambiguous_tokens_at_the_question()
    {
        var invalid = new FormFormulaToken[][]
        {
            [], [Number(1), Number(2)], [Op(FormFormulaOperator.Add), Number(1)], [Number(1), Op(FormFormulaOperator.Add)],
            [new(FormFormulaTokenKind.Open), Number(1)], [Number(1), new(FormFormulaTokenKind.Close)],
            [new(FormFormulaTokenKind.Open), new(FormFormulaTokenKind.Close)],
            [new(FormFormulaTokenKind.Question, FieldId: Guid.Empty)],
            [new(FormFormulaTokenKind.CatalogField, FieldId: QuestionId)],
            [new(FormFormulaTokenKind.Number, Number: 1, FieldId: QuestionId)], [new((FormFormulaTokenKind)99)],
        };

        Assert.All(invalid, tokens => Assert.Equal(FormDraftErrors.FormulaInvalidCode, FormFormula.Create(4, tokens, 2).Error.Code));
        Assert.Equal(FormDraftErrors.FormulaInvalidCode, FormFormula.Create(4, [Number(1)], 7).Error.Code);
    }

    [Theory]
    [InlineData("2.205", "2.20")]
    [InlineData("2.215", "2.22")]
    [InlineData("-2.205", "-2.20")]
    public void Formula_rounds_to_the_even_neighbor(string input, string expected)
    {
        var formula = Create([Number(decimal.Parse(input, CultureInfo.InvariantCulture))], decimals: 2);
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Evaluate(formula));
    }

    [Fact]
    public void Row_sum_uses_the_rounded_amount_for_each_item_and_skips_missing_items()
    {
        var currency = CurrencyCode.Create("ARS").Value;
        var item = Create([new(FormFormulaTokenKind.Question, FieldId: QuestionId), Op(FormFormulaOperator.Multiply),
            new(FormFormulaTokenKind.CatalogField, FieldId: CatalogQuestionId, CatalogFieldId: CatalogFieldId)], 2, currency);
        decimal? CalculateItem(decimal? count) => FormFormulaEvaluator.Evaluate(item,
            id => id == QuestionId ? count : null,
            (id, field) => id == CatalogQuestionId && field == CatalogFieldId ? 2.205m : null,
            _ => []);

        var total = Create([new(FormFormulaTokenKind.RowSum, FieldId: RowQuestionId)], 2, currency);
        decimal? EvaluateTotal(params decimal?[] rows) => FormFormulaEvaluator.Evaluate(total,
            _ => null, (_, _) => null, id => id == RowQuestionId ? rows : []);

        Assert.Equal(2.20m, CalculateItem(1));
        Assert.Equal(4.40m, EvaluateTotal(CalculateItem(1), CalculateItem(null), CalculateItem(1)));
        Assert.Equal(0m, EvaluateTotal(0, null));
        Assert.Null(EvaluateTotal(null, null));
        Assert.Null(EvaluateTotal());
    }

    [Fact]
    public void Formula_leaves_missing_data_division_by_zero_and_overflow_unanswered()
    {
        var missing = Create([new(FormFormulaTokenKind.Question, FieldId: QuestionId)]);
        var divideByZero = Create([Number(1), Op(FormFormulaOperator.Divide), Number(0)]);
        var overflow = Create([Number(decimal.MaxValue), Op(FormFormulaOperator.Add), Number(1)]);
        var countTooLarge = Create([Number(1_000_000_000_000_000m)]);
        var currency = CurrencyCode.Create("ARS").Value;
        var amountRoundsOutOfRange = Create([Number(9_999_999_999_999.995m)], 2, currency);

        Assert.Null(Evaluate(missing));
        Assert.Null(Evaluate(divideByZero));
        Assert.Null(Evaluate(overflow));
        Assert.Null(Evaluate(countTooLarge));
        Assert.Null(Evaluate(amountRoundsOutOfRange));
        Assert.Equal(999_999_999_999_999m, Evaluate(Create([Number(999_999_999_999_999m)])));
        Assert.Equal(9_999_999_999_999.99m, Evaluate(Create([Number(9_999_999_999_999.99m)], 2, currency)));
    }

    private static FormFormula Create(IReadOnlyList<FormFormulaToken> tokens, int decimals = 0, CurrencyCode? currency = null) =>
        FormFormula.Create(0, tokens, decimals, currency).Value;

    private static decimal? Evaluate(FormFormula formula) =>
        FormFormulaEvaluator.Evaluate(formula, _ => null, (_, _) => null, _ => []);

    private static FormFormulaToken Number(decimal value) => new(FormFormulaTokenKind.Number, Number: value);

    private static FormFormulaToken Op(FormFormulaOperator @operator) => new(FormFormulaTokenKind.Operator, Operator: @operator);
}

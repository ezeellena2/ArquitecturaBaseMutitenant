using System.Diagnostics;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormFormulaEvaluator
{
    private const decimal NumberOverflowLimit = 1_000_000_000_000_000m;
    private const decimal MoneyOverflowLimit = 10_000_000_000_000m;

    /// <summary>Evalúa datos sellados ya resueltos por el llamador. Una suma usa los valores redondeados de sus ítems.</summary>
    public static decimal? Evaluate(FormFormula formula, Func<Guid, decimal?> questionValue,
        Func<Guid, Guid, decimal?> catalogFieldValue, Func<Guid, IEnumerable<decimal?>> rowValues)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(questionValue);
        ArgumentNullException.ThrowIfNull(catalogFieldValue);
        ArgumentNullException.ThrowIfNull(rowValues);

        var values = new Stack<decimal>();
        try
        {
            foreach (var token in formula.EvaluationTokens)
            {
                decimal? value = token.Kind switch
                {
                    FormFormulaTokenKind.Number => token.Number,
                    FormFormulaTokenKind.Question => questionValue(token.FieldId!.Value),
                    FormFormulaTokenKind.CatalogField => catalogFieldValue(token.FieldId!.Value, token.CatalogFieldId!.Value),
                    FormFormulaTokenKind.RowSum => SumRows(rowValues(token.FieldId!.Value)),
                    FormFormulaTokenKind.Operator => Apply(token.Operator!.Value, values),
                    _ => throw new UnreachableException(),
                };
                if (value is not { } present) return null;
                values.Push(present);
            }

            var rounded = decimal.Round(values.Pop(), formula.Decimals, MidpointRounding.ToEven);
            var limit = formula.Currency is null ? NumberOverflowLimit : MoneyOverflowLimit;
            return decimal.Abs(rounded) < limit ? rounded : null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static decimal? Apply(FormFormulaOperator operation, Stack<decimal> values)
    {
        var right = values.Pop();
        var left = values.Pop();
        return operation switch
        {
            FormFormulaOperator.Add => left + right,
            FormFormulaOperator.Subtract => left - right,
            FormFormulaOperator.Multiply => left * right,
            FormFormulaOperator.Divide => right == 0 ? null : left / right,
            _ => throw new UnreachableException(),
        };
    }

    private static decimal? SumRows(IEnumerable<decimal?> rows)
    {
        decimal? sum = null;
        foreach (var row in rows)
        {
            if (row is { } value) sum = sum.GetValueOrDefault() + value;
        }

        return sum;
    }
}

using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormFormulaTokenKind
{
    Number,
    Question,
    CatalogField,
    RowSum,
    Operator,
    Open,
    Close,
}

public enum FormFormulaOperator
{
    Add,
    Subtract,
    Multiply,
    Divide,
}

/// <summary>Una pieza de fórmula, con los identificadores de las preguntas y sus campos ya resueltos.</summary>
public sealed record FormFormulaToken(FormFormulaTokenKind Kind, decimal? Number = null, Guid? FieldId = null,
    Guid? CatalogFieldId = null, FormFormulaOperator? Operator = null)
{
    public override string ToString() => nameof(FormFormulaToken);
}

/// <summary>Fórmula válida con sus operaciones ordenadas por precedencia, sin datos de la respuesta.</summary>
public sealed class FormFormula
{
    private FormFormula(IReadOnlyList<FormFormulaToken> evaluationTokens, int decimals, CurrencyCode? currency)
    {
        EvaluationTokens = evaluationTokens;
        Decimals = decimals;
        Currency = currency;
    }

    public int Decimals { get; }
    public CurrencyCode? Currency { get; }
    internal IReadOnlyList<FormFormulaToken> EvaluationTokens { get; }

    public static Result<FormFormula> Create(int questionIndex, IReadOnlyList<FormFormulaToken> tokens, int decimals, CurrencyCode? currency = null)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        var output = new List<FormFormulaToken>(tokens.Count);
        return ValidScale(decimals, currency) && Compile(tokens, output, allowIncomplete: false)
            ? new FormFormula(output, decimals, currency)
            : FormDraftErrors.FormulaInvalid(questionIndex);
    }

    internal static bool IsValidDraft(IReadOnlyList<FormFormulaToken> tokens, int decimals, CurrencyCode? currency) =>
        ValidScale(decimals, currency) && Compile(tokens, new List<FormFormulaToken>(tokens.Count), allowIncomplete: true);

    private static bool ValidScale(int decimals, CurrencyCode? currency) => decimals >= 0
        && decimals <= (currency is null ? FormDraft.MaxNumberDecimals : FormCatalogItem.MaxDecimalDigits);

    private static bool Compile(IReadOnlyList<FormFormulaToken> tokens, List<FormFormulaToken> output, bool allowIncomplete)
    {
        // La pila de operadores evita recursión incluso con paréntesis muy anidados.
        var operators = new Stack<FormFormulaToken>();
        var expectsValue = true;
        foreach (var token in tokens)
        {
            if (token is null) return false;
            switch (token.Kind)
            {
                case FormFormulaTokenKind.Open when expectsValue && IsPunctuation(token) && token.Operator is null:
                    operators.Push(token);
                    break;
                case FormFormulaTokenKind.Close when !expectsValue && IsPunctuation(token) && token.Operator is null:
                    if (!CloseGroup(operators, output)) return false;
                    break;
                case FormFormulaTokenKind.Operator when !expectsValue && IsPunctuation(token)
                    && token.Operator is { } operation && Enum.IsDefined(operation):
                    while (operators.TryPeek(out var pending) && pending.Operator is { } other
                        && Precedence(other) >= Precedence(operation))
                        output.Add(operators.Pop());
                    operators.Push(token);
                    expectsValue = true;
                    break;
                default:
                    if (!expectsValue || !IsValue(token)) return false;
                    output.Add(token);
                    expectsValue = false;
                    break;
            }
        }

        if (expectsValue || operators.Any(token => token.Kind == FormFormulaTokenKind.Open))
            return allowIncomplete;
        while (operators.TryPop(out var pending)) output.Add(pending);

        return true;
    }

    private static bool CloseGroup(Stack<FormFormulaToken> operators, List<FormFormulaToken> output)
    {
        while (operators.TryPop(out var token))
        {
            if (token.Kind == FormFormulaTokenKind.Open) return true;
            output.Add(token);
        }

        return false;
    }

    private static int Precedence(FormFormulaOperator operation) =>
        operation is FormFormulaOperator.Multiply or FormFormulaOperator.Divide ? 2 : 1;

    private static bool IsPunctuation(FormFormulaToken token) =>
        token.Number is null && token.FieldId is null && token.CatalogFieldId is null;

    private static bool IsValue(FormFormulaToken token) => token.Operator is null && token.Kind switch
    {
        FormFormulaTokenKind.Number => token.Number is not null && token.FieldId is null && token.CatalogFieldId is null,
        FormFormulaTokenKind.Question or FormFormulaTokenKind.RowSum =>
            token.Number is null && IsId(token.FieldId) && token.CatalogFieldId is null,
        FormFormulaTokenKind.CatalogField => token.Number is null && IsId(token.FieldId) && IsId(token.CatalogFieldId),
        _ => false,
    };

    private static bool IsId(Guid? id) => id.HasValue && id.Value != Guid.Empty;
}

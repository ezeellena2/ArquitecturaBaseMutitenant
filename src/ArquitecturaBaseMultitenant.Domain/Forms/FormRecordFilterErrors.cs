using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores de filtros y orden al consultar o exportar respuestas (E15); los textos están en FormsTexts.</summary>
public static class FormRecordFilterErrors
{
    public const string InvalidCode = "Forms.RecordFilter.Invalid";

    public static Error Invalid(int index) => FieldInvalid($"conditions.{index}");

    /// <summary>Un filtro u orden inválido fuera de una condición puntual (<c>received</c>, <c>sort</c> o <c>dimension</c>).</summary>
    public static Error FieldInvalid(string field) =>
        new ValidationError(InvalidCode, "This filter isn't valid.",
            new Dictionary<string, string[]> { [field] = [InvalidCode] }, ErrorType.Validation);
}

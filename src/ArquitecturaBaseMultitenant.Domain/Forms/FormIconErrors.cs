using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores al elegir la marca visual de un formulario o catálogo.</summary>
public static class FormIconErrors
{
    public const string UnchangedCode = "Forms.Icon.Unchanged";
    public const string InvalidCode = "Forms.Icon.Invalid";
    public static readonly Error Invalid = new ValidationError(InvalidCode, "Choose a single valid emoji.",
        new Dictionary<string, string[]> { ["icon"] = [InvalidCode] }, ErrorType.Validation);
}

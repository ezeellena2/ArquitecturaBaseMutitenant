using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores de la definición de un formulario y su prefijo (E14, §4); los textos están en FormsTexts.</summary>
public static class FormDefinitionErrors
{
    public const string NotFoundCode = "Forms.Definition.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "We couldn't find the form.");

    public const string PrefixTakenCode = "Forms.Definition.PrefixTaken";
    public static readonly Error PrefixTaken = Field(PrefixTakenCode, "Another form already uses this prefix.", "prefix", ErrorType.Conflict);

    public const string PrefixLockedCode = "Forms.Definition.PrefixLocked";
    public static readonly Error PrefixLocked = Field(PrefixLockedCode, "The prefix is fixed once published.", "prefix", ErrorType.Conflict);

    public const string PrefixInvalidCode = "Forms.Definition.PrefixInvalid";
    public static readonly Error PrefixInvalid = Field(PrefixInvalidCode, "1 to 12 capital letters or digits, a letter first.", "prefix", ErrorType.Validation);

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, type);
}

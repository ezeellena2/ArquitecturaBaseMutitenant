using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores de los datos de las personas y de sus valores (E16); los textos están en FormsTexts.</summary>
public static class FormPersonDataErrors
{
    public const string NotFoundCode = "Forms.PersonData.NotFound";
    /// <summary>El dato es de otra organización o no existe.</summary>
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "We couldn't find that data item.");
    public const string AmbiguousCode = "Forms.PersonData.Ambiguous";
    /// <summary>Varios datos parecidos al que nombra una acción del asistente: solo vuelve al modelo, nunca como HTTP.</summary>
    public static readonly Error Ambiguous = Error.Validation(AmbiguousCode, "More than one data item matches.");
    public const string MemberNotFoundCode = "Forms.PersonData.MemberNotFound";
    /// <summary>La persona no es miembro de la organización.</summary>
    public static readonly Error MemberNotFound = Error.NotFound(MemberNotFoundCode, "That person isn't in the organization.");
    public const string TooManyCode = "Forms.PersonData.TooMany";
    /// <summary>Más de 20 datos activos, también al reactivar uno.</summary>
    public static readonly Error TooMany = Error.Conflict(TooManyCode, "You reached 20 data items, the limit for an organization.");
    public const string NameDuplicateCode = "Forms.PersonData.NameDuplicate";
    public static readonly Error NameDuplicate = Field(NameDuplicateCode, "There's already a data item with that name.", "name", ErrorType.Validation);
    public const string KeyInvalidCode = "Forms.PersonData.KeyInvalid";
    /// <summary>La clave no cumple <c>^[a-z][a-z0-9_]{0,39}$</c>.</summary>
    public static readonly Error KeyInvalid =
        Field(KeyInvalidCode, "Use lowercase letters, numbers or \"_\", starting with a letter, up to 40.", "key", ErrorType.Validation);
    public const string KeyDuplicateCode = "Forms.PersonData.KeyDuplicate";
    /// <summary>Otro dato de la organización, también uno dado de baja, ya tiene esa clave.</summary>
    public static readonly Error KeyDuplicate = Field(KeyDuplicateCode, "Another data item already uses that key.", "key", ErrorType.Validation);
    public const string SourceInvalidCode = "Forms.PersonData.SourceInvalid";
    /// <summary>La fuente no es un catálogo a mano activo de la organización.</summary>
    public static readonly Error SourceInvalid = Field(SourceInvalidCode, "Choose an active manual catalog.", "catalogId", ErrorType.Validation);
    public const string InUseCode = "Forms.PersonData.InUse";
    /// <summary>
    /// Cambiar el tipo o el catálogo de un dato que filtra preguntas del borrador o de la versión activa de un formulario, o darlo
    /// de baja. Como <see cref="FormCatalogErrors.FieldInUse"/>, <c>forms</c> trae hasta tres preguntas que lo usan, y es
    /// <c>null</c> sin <c>forms.read</c>.
    /// </summary>
    public static Error InUse(IReadOnlyList<FormCatalogFieldUsage>? forms) =>
        Error.Conflict(InUseCode, "A form uses it: you can't change its type or catalog or deactivate it.",
            new Dictionary<string, object?> { ["forms"] = forms });
    public const string ValueRemovalNotConfirmedCode = "Forms.PersonData.ValueRemovalNotConfirmed";
    /// <summary>Cambiar el tipo o el catálogo de un dato con valores sin <c>confirmValueRemoval</c>: <c>count</c> es cuántas personas lo tienen.</summary>
    public static Error ValueRemovalNotConfirmed(int count) =>
        Field(ValueRemovalNotConfirmedCode, "Confirm that the values will be deleted.", "type", ErrorType.Validation)
            with
        { Metadata = new Dictionary<string, object?> { ["count"] = count } };
    public const string ValueInvalidCode = "Forms.PersonData.ValueInvalid";
    /// <summary>Un dato dado de baja, un texto largo o una opción que no es de su fuente, en <c>values.{id del dato}</c>.</summary>
    public static Error ValueInvalid(Guid personDataId) =>
        Field(ValueInvalidCode, "This value isn't valid.", $"values.{personDataId}", ErrorType.Validation);

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, type);
}

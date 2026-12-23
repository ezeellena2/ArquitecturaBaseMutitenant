using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores de un catálogo y sus opciones (E12, §5); los textos están en FormsTexts.</summary>
public static class FormCatalogErrors
{
    public const string NotFoundCode = "Forms.Catalog.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "Catalog not found.");
    public const string AmbiguousCode = "Forms.Catalog.Ambiguous";
    /// <summary>Más de un catálogo se parece al nombre que escribió el asistente: vuelve al modelo, nunca como respuesta HTTP.</summary>
    public static readonly Error Ambiguous = Error.Validation(AmbiguousCode, "More than one catalog matches.");
    public const string ItemNotFoundCode = "Forms.Catalog.ItemNotFound";
    /// <summary>La opción no es de ese catálogo, en <c>deleteItems.{i}</c> o <c>moves.{i}</c>.</summary>
    public static Error ItemNotFound(string field) => Field(ItemNotFoundCode, "That option isn't in this catalog.", field, ErrorType.NotFound);
    public const string ItemInUseCode = "Forms.Catalog.ItemInUse";
    /// <summary>
    /// Borrar una opción que algo usa (129): no se borra ninguna, y <c>uses</c> dice qué la usa, sin repetir; desde la E13,
    /// <see cref="UsedByOptions"/> cuando un campo activo de otro catálogo la tiene como valor, y desde la E16, al final,
    /// <see cref="UsedByForms"/> y <see cref="UsedByPeople"/>.
    /// </summary>
    public static Error ItemInUse(int index, IReadOnlyList<string> uses) =>
        Field(ItemInUseCode, "It can't be deleted because it's in use.", $"deleteItems.{index}", ErrorType.Conflict)
            with
        { Metadata = new Dictionary<string, object?> { ["uses"] = uses } };
    /// <summary>El uso de <see cref="ItemInUse"/> por las opciones de otro catálogo, con su frase en el front (E13).</summary>
    public const string UsedByOptions = "options";
    /// <summary>El uso de <see cref="ItemInUse"/> por una respuesta de un formulario, con su frase en el front (E14, 129).</summary>
    public const string UsedByRecords = "records";
    /// <summary>
    /// El uso de <see cref="ItemInUse"/> por un filtro fijo del borrador o de la versión activa de un formulario, con su frase en el
    /// front (E16, 129).
    /// </summary>
    public const string UsedByForms = "forms";
    /// <summary>El uso de <see cref="ItemInUse"/> por los datos de una persona, con su frase en el front (E16, 129).</summary>
    public const string UsedByPeople = "people";
    public const string DuplicateCodeCode = "Forms.Catalog.DuplicateCode";
    /// <summary>El código ya existe en el catálogo: <c>n</c> es el número de la opción que ya lo tiene.</summary>
    public static Error DuplicateCode(int index, int optionNumber) =>
        Field(DuplicateCodeCode, "Another option already has that code.", $"items.{index}.code", ErrorType.Validation)
            with
        { Metadata = new Dictionary<string, object?> { ["n"] = optionNumber } };
    public const string TooManyItemsCode = "Forms.Catalog.TooManyItems";
    public static readonly Error TooManyItems = Error.Conflict(TooManyItemsCode, "The catalog reached its maximum number of options.");
    public const string ValueRequiredCode = "Forms.Catalog.ValueRequired";
    public static Error ValueRequired(int index) => Field(ValueRequiredCode, "Enter the value.", $"items.{index}.value", ErrorType.Validation);
    public const string ValueInvalidCode = "Forms.Catalog.ValueInvalid";
    /// <summary>El valor no es del tipo del catálogo; el mensaje del campo dice qué escribir según el tipo.</summary>
    public static Error ValueInvalid(int index, FormCatalogValueType valueType) =>
        new ValidationError(ValueInvalidCode, "The value doesn't match the catalog's type.",
            new Dictionary<string, string[]> { [$"items.{index}.value"] = [ValueInvalidCode + "." + valueType] }, ErrorType.Validation);
    public const string MoveOutOfRangeCode = "Forms.Catalog.MoveOutOfRange";
    public static readonly Error MoveOutOfRange = Error.Conflict(MoveOutOfRangeCode, "It can't move any further.");
    public const string DeletionBlockedCode = "Forms.Catalog.DeletionBlocked";
    public static Error DeletionBlocked(string reason) => Error.Conflict(DeletionBlockedCode, "This catalog can't be deleted.",
        new Dictionary<string, object?> { ["reason"] = reason });

    public const string NotProposedCode = "Forms.Catalog.NotProposed";
    public static readonly Error NotProposed = Error.Conflict(NotProposedCode, "That catalog isn't waiting for approval.");
    public const string ApprovalPendingCode = "Forms.Catalog.ApprovalPending";
    public static readonly Error ApprovalPending = Error.Conflict(ApprovalPendingCode, "To activate it, use “Approve and activate”.");
    public const string InactiveCode = "Forms.Catalog.Inactive";
    public static readonly Error Inactive = Error.Conflict(InactiveCode, "The catalog is deactivated.");
    public const string WrongSourceCode = "Forms.Catalog.WrongSource";
    public static readonly Error WrongSource = Error.Conflict(WrongSourceCode, "That doesn't match this catalog's source.");
    public const string SampleRequiredCode = "Forms.Catalog.SampleRequired";
    public static readonly Error SampleRequired = Field(SampleRequiredCode, "Choose a person.", "sampleMemberId", ErrorType.Validation);
    public const string FiltersInvalidCode = "Forms.Catalog.FiltersInvalid";
    public static Error FiltersInvalid(int index) => FiltersFieldInvalid($"conditions.{index}");
    /// <summary>Unos filtros que no corresponden a la fuente fuera de una condición: <c>sourceVersion</c>, <c>detail</c> o <c>sort</c>.</summary>
    public static Error FiltersFieldInvalid(string field) => Field(FiltersInvalidCode, "Check this condition.", field, ErrorType.Validation);
    public const string SampleMemberNotFoundCode = "Forms.Catalog.SampleMemberNotFound";
    public static readonly Error SampleMemberNotFound = Field(SampleMemberNotFoundCode, "That person is no longer in the organization.", "sampleMemberId", ErrorType.Validation);
    public const string SampleContactNotFoundCode = "Forms.Catalog.SampleContactNotFound";
    public static readonly Error SampleContactNotFound = Field(SampleContactNotFoundCode, "That customer is no longer in Customers.", "sampleContactId", ErrorType.Validation);
    public const string ItemTextTooLongCode = "Forms.Catalog.ItemTextTooLong";
    public static Error ItemTextTooLong(int index) => Field(ItemTextTooLongCode, "The text is too long.", $"items.{index}.text", ErrorType.Validation);
    public const string ItemDetailTooLongCode = "Forms.Catalog.ItemDetailTooLong";
    public static Error ItemDetailTooLong(int index) => Field(ItemDetailTooLongCode, "The detail is too long.", $"items.{index}.detail", ErrorType.Validation);

    // Los campos de las opciones (E13). El campo del error es el de la lista del pedido (fields.{i} o items.{i}.fields.{id del campo});
    // los textos con un dato ({name}, {count}, {type}, {n}, {min} o {max}) llegan ya armados con la cultura del pedido en message.
    public const string TooManyFieldsCode = "Forms.Catalog.TooManyFields";
    /// <summary>Más de 20 campos activos: los quitados no cuentan.</summary>
    public static readonly Error TooManyFields = Field(TooManyFieldsCode, "The catalog reached its maximum number of fields.", "fields", ErrorType.Validation);
    public const string FieldKeyDuplicateCode = "Forms.Catalog.FieldKeyDuplicate";
    /// <summary>Dos campos activos con la misma clave; <paramref name="message"/> nombra al otro campo.</summary>
    public static Error FieldKeyDuplicate(int index, string message) =>
        Field(FieldKeyDuplicateCode, "Another field already uses that key.", $"fields.{index}.key", ErrorType.Validation, message);
    public const string FieldInvalidCode = "Forms.Catalog.FieldInvalid";
    /// <summary>Un tipo, una regla o una fuente fuera de lo permitido, otra clave en un campo guardado o un campo en un catálogo que no es a mano.</summary>
    public static Error FieldInvalid(int index) => Field(FieldInvalidCode, "Check this field's type, rules or catalog.", $"fields.{index}", ErrorType.Validation);
    public const string FieldRemovalNotConfirmedCode = "Forms.Catalog.FieldRemovalNotConfirmed";
    /// <summary>
    /// Quitar un campo con valores sin nombrarlo en <c>confirmedFieldRemovals</c>. Como no está en el pedido, <paramref name="index"/>
    /// es el lugar que tenía entre los activos: el de <c>fields[i]</c> en el detalle que se leyó.
    /// </summary>
    public static Error FieldRemovalNotConfirmed(int index, string message) =>
        Field(FieldRemovalNotConfirmedCode, "Confirm that the field's values are removed.", $"fields.{index}", ErrorType.Validation, message);
    public const string FieldTypeNotConvertibleCode = "Forms.Catalog.FieldTypeNotConvertible";
    /// <summary>Valores que no convierten al tipo nuevo: las primeras filas en orden de posición y cuántas son en total.</summary>
    public static Error FieldTypeNotConvertible(int index, string message, int invalidCount, IReadOnlyList<FormCatalogInvalidRow> invalidRows) =>
        Field(FieldTypeNotConvertibleCode, "Some values can't be converted to the new type.", $"fields.{index}.type", ErrorType.Validation, message)
            with
        { Metadata = InvalidRows(invalidCount, invalidRows) };
    public const string FieldValuesIncompatibleCode = "Forms.Catalog.FieldValuesIncompatible";
    /// <summary>Valores que no cumplen una regla nueva (único o el límite), con sus filas como en <see cref="FieldTypeNotConvertible"/>.</summary>
    public static Error FieldValuesIncompatible(int index, string message, int invalidCount, IReadOnlyList<FormCatalogInvalidRow> invalidRows) =>
        Field(FieldValuesIncompatibleCode, "Some values don't meet the new rule.", $"fields.{index}", ErrorType.Validation, message)
            with
        { Metadata = InvalidRows(invalidCount, invalidRows) };
    public const string FieldValuesMissingCode = "Forms.Catalog.FieldValuesMissing";
    /// <summary>Opciones activas sin valor al volver obligatorio un campo.</summary>
    public static Error FieldValuesMissing(int index, string message) =>
        Field(FieldValuesMissingCode, "Some active options have no value.", $"fields.{index}.required", ErrorType.Validation, message);
    public const string FieldValueInvalidCode = "Forms.Catalog.FieldValueInvalid";
    /// <summary>El valor de una opción no es del tipo del campo o no cumple su límite; <paramref name="message"/> dice cuál.</summary>
    public static Error FieldValueInvalid(int index, Guid fieldId, string message) =>
        Field(FieldValueInvalidCode, "The value doesn't match the field.", FieldValue(index, fieldId), ErrorType.Validation, message);
    public const string FieldValueRequiredCode = "Forms.Catalog.FieldValueRequired";
    /// <summary>Falta el valor de un campo obligatorio en una opción activa.</summary>
    public static Error FieldValueRequired(int index, Guid fieldId) =>
        Field(FieldValueRequiredCode, "Fill in this value.", FieldValue(index, fieldId), ErrorType.Validation);
    public const string FieldValueDuplicateCode = "Forms.Catalog.FieldValueDuplicate";
    /// <summary>Un valor único que ya tiene otra opción activa; <paramref name="message"/> dice cuál.</summary>
    public static Error FieldValueDuplicate(int index, Guid fieldId, string message) =>
        Field(FieldValueDuplicateCode, "Another option already has that value.", FieldValue(index, fieldId), ErrorType.Validation, message);
    public const string SourceInUseCode = "Forms.Catalog.SourceInUse";
    /// <summary>
    /// Dar de baja un catálogo que es fuente de campos activos de otros catálogos (también de uno dado de baja) o, desde la E16, de
    /// datos activos de las personas: se corrige quitando esos campos o dando de baja esos datos, no pone el editor en conflicto.
    /// </summary>
    public static readonly Error SourceInUse =
        Error.Conflict(SourceInUseCode, "Fields in other catalogs or people data use this catalog.");
    public const string PresentationInvalidCode = "Forms.Catalog.PresentationInvalid";
    /// <summary>Un lugar de la presentación que no existe, repetido, o el título sin lugar.</summary>
    public static readonly Error PresentationInvalid = Field(PresentationInvalidCode, "Check what goes in the title and the description.", "presentation", ErrorType.Validation);
    public const string FieldInUseCode = "Forms.Catalog.FieldInUse";
    /// <summary>El uso de <see cref="FieldInUse"/> en la presentación de una pregunta «De un catálogo» (E14, T22).</summary>
    public const string FieldUsedByPresentation = "presentation";
    /// <summary>
    /// El uso de <see cref="FieldInUse"/> en un filtro de una pregunta «De un catálogo» (E16): el campo no se quita ni cambia de
    /// papel, tipo o fuente.
    /// </summary>
    public const string FieldUsedByFilters = "filters";
    public const string FieldUsedByCalculations = "calculations";
    /// <summary>
    /// Quitar un campo de las opciones que usa un formulario (E14, T22), o cambiarle el papel, el tipo o la fuente si lo usa un
    /// filtro (E16): <c>uses</c> dice dónde (<see cref="FieldUsedByPresentation"/> y, al final, <see cref="FieldUsedByFilters"/>)
    /// y <c>forms</c> trae hasta tres preguntas que lo usan (<c>null</c> sin <c>forms.read</c>).
    /// </summary>
    public static Error FieldInUse(int index, IReadOnlyList<string> uses, IReadOnlyList<FormCatalogFieldUsage>? forms) =>
        Field(FieldInUseCode, "A form uses this field.", $"fields.{index}", ErrorType.Conflict)
            with
        { Metadata = new Dictionary<string, object?> { ["uses"] = uses, ["forms"] = forms } };

    private static string FieldValue(int index, Guid fieldId) => $"items.{index}.fields.{fieldId}";

    private static Dictionary<string, object?> InvalidRows(int invalidCount, IReadOnlyList<FormCatalogInvalidRow> invalidRows) =>
        new() { ["invalidCount"] = invalidCount, ["invalidRows"] = invalidRows };

    private static ValidationError Field(string code, string description, string field, ErrorType type, string message) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [message] }, type);

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        Field(code, description, field, type, code);
}

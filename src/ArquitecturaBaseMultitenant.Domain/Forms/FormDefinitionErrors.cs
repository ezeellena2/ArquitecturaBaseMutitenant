using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores de la definición de un formulario y su prefijo (E14, §4); los textos están en FormsTexts.</summary>
public static class FormDefinitionErrors
{
    public const string NotFoundCode = "Forms.Definition.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "We couldn't find the form.");

    public const string MissingFormIdsKey = "formIds";
    /// <summary>El mismo 404 para un pedido que nombra varios, con los que faltan: la pantalla los saca de lo elegido sin buscarlos de a uno.</summary>
    public static Error NotFoundAmong(IEnumerable<Guid> missingFormIds) =>
        Error.NotFound(NotFoundCode, NotFound.Description,
            new Dictionary<string, object?> { [MissingFormIdsKey] = missingFormIds.ToArray() });

    public const string PrefixTakenCode = "Forms.Definition.PrefixTaken";
    public static readonly Error PrefixTaken = Field(PrefixTakenCode, "Another form already uses this prefix.", "prefix", ErrorType.Conflict);

    public const string PrefixLockedCode = "Forms.Definition.PrefixLocked";
    public static readonly Error PrefixLocked = Field(PrefixLockedCode, "The prefix is fixed once published.", "prefix", ErrorType.Conflict);

    public const string PrefixInvalidCode = "Forms.Definition.PrefixInvalid";
    public static readonly Error PrefixInvalid = Field(PrefixInvalidCode, "1 to 12 capital letters or digits, a letter first.", "prefix", ErrorType.Validation);

    public const string OfferWhenTooLongCode = "Forms.Definition.OfferWhenTooLong";
    public static readonly Error OfferWhenTooLong =
        Field(OfferWhenTooLongCode, "The offer description is too long.", "offerWhen", ErrorType.Validation);

    // El ciclo de vida (E17): dar de baja y borrar.
    public const string AlreadyDeactivatedCode = "Forms.Definition.AlreadyDeactivated";
    public static readonly Error AlreadyDeactivated = Error.Conflict(AlreadyDeactivatedCode, "This form is already deactivated.");

    public const string NotPublishedCode = "Forms.Definition.NotPublished";
    public static readonly Error NotPublished = Error.Conflict(NotPublishedCode, "This form has no published version.");

    public const string HasRecordsCode = "Forms.Definition.HasRecords";
    public static readonly Error HasRecords = Error.Conflict(HasRecordsCode, "It has responses and can't be deleted.");

    public const string AmbiguousCode = "Forms.Definition.Ambiguous";
    /// <summary>Más de un formulario se parece al nombre que escribió el asistente: vuelve al modelo, nunca como respuesta HTTP.</summary>
    public static readonly Error Ambiguous = Error.Validation(AmbiguousCode, "More than one form matches.");

    public const string HasOpenSendsCode = "Forms.Definition.HasOpenSends";
    public static readonly Error HasOpenSends = Error.Conflict(HasOpenSendsCode, "It has open sends and can't be deleted.");

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, type);
}

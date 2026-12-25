using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores al capturar o consultar una respuesta de un formulario (E14 y E15); los textos están en FormsTexts.</summary>
public static class FormRecordErrors
{
    public const string FileNotFoundCode = "Forms.Record.FileNotFound";
    public static readonly Error FileNotFound = Error.NotFound(FileNotFoundCode, "We couldn't find the file.");
    public const string FileRejectedCode = "Forms.Record.FileRejected";
    public static readonly Error FileRejected = Error.Validation(FileRejectedCode, "A file isn't what it claims to be.");
    public const string FileDownloadFailedCode = "Forms.Record.FileDownloadFailed";

    public const string NotFoundCode = "Forms.Record.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "We couldn't find that response.");

    public const string InvalidResponseCode = "Forms.Record.InvalidResponse";
    public static readonly Error InvalidResponse = Error.Validation(InvalidResponseCode, "The response doesn't match.");

    /// <summary>No es un número, o tiene más cifras o decimales de los que se pueden guardar.</summary>
    public const string NumberInvalidCode = "Forms.Record.NumberInvalid";
    public static readonly Error NumberInvalid = Error.Validation(NumberInvalidCode, "The number isn't valid or has too many digits.");
    public const string NumberDecimalsCode = "Forms.Record.NumberDecimals";
    public static readonly Error NumberDecimals = Error.Validation(NumberDecimalsCode, "The number has more decimals than the question allows.");

    public const string RowsInvalidCode = "Forms.Record.RowsInvalid";
    public static readonly Error RowsInvalid = Error.Validation(RowsInvalidCode, "We couldn't save the items in the response.");

    public const string ReplayConflictCode = "Forms.Record.ReplayConflict";
    public static readonly Error ReplayConflict = Error.Conflict(ReplayConflictCode, "The response arrived again, different.");

    public const string NotAllowedCode = "Forms.Record.NotAllowed";
    public static readonly Error NotAllowed = Error.Forbidden(NotAllowedCode, "They can no longer answer forms.");

    public static readonly Error NotCorrectable = Error.Conflict("Forms.Record.NotCorrectable", "This response can no longer be changed.");
    public static readonly Error Superseded = Error.Conflict("Forms.Record.Superseded", "This response was replaced by a correction.");
    public static readonly Error AlreadyVoided = Error.Conflict("Forms.Record.AlreadyVoided", "This response was already voided.");
    public static readonly Error ReasonRequired = Error.Validation("Forms.Record.ReasonRequired", "Enter the reason.");
    public static readonly Error ReasonTooLong = Error.Validation("Forms.Record.ReasonTooLong", "Use no more than 500 characters for the reason.");

    public const string LocationInvalidCode = "Forms.Record.LocationInvalid";
    public static readonly Error LocationInvalid = Error.Validation(LocationInvalidCode, "The location is invalid.");

    public const string OptionWithdrawnCode = "Forms.Record.OptionWithdrawn";
    public static Error OptionWithdrawn(string? fieldLabel = null) => fieldLabel is null
        ? Error.Conflict(OptionWithdrawnCode, "They chose a deactivated option.")
        : Error.Conflict(OptionWithdrawnCode, "They chose a deactivated option.",
            new Dictionary<string, object?> { ["fieldLabel"] = fieldLabel });
}

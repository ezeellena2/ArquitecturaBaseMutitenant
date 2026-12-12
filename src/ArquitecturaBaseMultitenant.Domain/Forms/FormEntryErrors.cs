using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Conflictos al cargar en la app contra el estado actual de un formulario.</summary>
public static class FormEntryErrors
{
    public static readonly Error VersionChanged = Error.Conflict("Forms.Entry.VersionChanged", "A new version is available.");
    public static readonly Error Deactivated = Error.Conflict("Forms.Entry.Deactivated", "This form is deactivated.");
    public static readonly Error NotForEmployees = Error.Conflict("Forms.Entry.NotForEmployees", "This form is only for customers.");
    public static readonly Error QuestionNotFound = Error.NotFound("Forms.Entry.QuestionNotFound", "We couldn't find that question.");
    public static readonly Error AnswersInvalid = Error.Validation("Forms.Entry.AnswersInvalid", "Check the highlighted answers.");
    public static readonly Error TooLarge = Error.PayloadTooLarge("Forms.Entry.TooLarge", "The response exceeds the upload limit.");
    public static readonly Error UploadTimedOut = Error.Validation("Forms.Entry.UploadTimedOut", "The upload took too long.");

    public static Error UploadBusy(int retryAfter) => Error.TooManyRequests("Forms.Entry.UploadBusy",
        "You're already sending a response. Wait for it to finish.", new Dictionary<string, object?> { ["retryAfter"] = retryAfter });

    public static Error UploadQueueFull(int retryAfter) => Error.TooManyRequests("Forms.Entry.UploadQueueFull",
        "Many responses are being uploaded. Try again in a moment.", new Dictionary<string, object?> { ["retryAfter"] = retryAfter });

    public static Error At(string path, Error error)
    {
        var aggregate = error.Type == ErrorType.Validation && error.Code is not (FormRecordErrors.LocationInvalidCode or EmailErrors.InvalidCode);
        return new ValidationError(aggregate ? AnswersInvalid.Code : error.Code,
            aggregate ? AnswersInvalid.Description : error.Description,
            new Dictionary<string, string[]>(StringComparer.Ordinal) { [path] = [error.Code] }, error.Type)
        { Metadata = error.Metadata };
    }
}

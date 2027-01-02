using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Errores estables de los pedidos de soporte y las señales de su proveedor.</summary>
public static class HelpdeskRequestErrors
{
    public const string SeenAheadCode = "Helpdesk.Request.SeenAhead";
    public static Error SeenAhead => Error.Conflict(SeenAheadCode, "The receipt is ahead of the available messages.");
    public const string NotFoundCode = "Helpdesk.Request.NotFound";
    public const string AmbiguousCode = "Helpdesk.Request.Ambiguous";
    public const string NotAllowedCode = "Helpdesk.Request.NotAllowed";
    public const string HourlyLimitReachedCode = "Helpdesk.Request.HourlyLimitReached";
    public const string UploadBusyCode = "Helpdesk.Request.UploadBusy";
    public const string UploadQueueFullCode = "Helpdesk.Request.UploadQueueFull";
    public const string TooManyFilesCode = "Helpdesk.Request.TooManyFiles";
    public const string FileTypeNotAllowedCode = "Helpdesk.Request.FileTypeNotAllowed";
    public const string DuplicateFileCode = "Helpdesk.Request.DuplicateFile";
    public const string FileTooLargeCode = "Helpdesk.Request.FileTooLarge";
    public const string FilesUnavailableCode = "Helpdesk.Request.FilesUnavailable";
    public const string InvalidSignatureCode = "Helpdesk.Webhook.InvalidSignature";
    public const string WebhookPayloadTooLargeCode = "Helpdesk.Webhook.PayloadTooLarge";

    public static Error NotFound => Error.NotFound(NotFoundCode, "The support request was not found.");
    public static Error Ambiguous => Error.Conflict(AmbiguousCode, "Several support requests match. Ask which one.");
    public static Error NotAllowed => Error.Conflict(NotAllowedCode, "The support request does not admit this change now.");
    public static Error InvalidSignature => Error.Unauthorized(InvalidSignatureCode, "Invalid support signal signature.");
    public static Error WebhookPayloadTooLarge => Error.PayloadTooLarge(WebhookPayloadTooLargeCode, "Support signal exceeds the allowed size.");
    public static Error HourlyLimitReached(int retryAfter) => Error.TooManyRequests(HourlyLimitReachedCode,
        "The hourly request limit was reached.", new Dictionary<string, object?> { ["retryAfter"] = Math.Max(1, retryAfter) });
    public static Error FilesUnavailable => Error.Conflict(FilesUnavailableCode, "Attachments are unavailable.");
    public static Error UploadBusy => Busy(UploadBusyCode, "An upload is already in progress.");
    public static Error UploadQueueFull => Busy(UploadQueueFullCode, "The upload queue is full.");
    public static Error FileTooLarge => FileError(FileTooLargeCode, "The image exceeds the maximum size.", ErrorType.PayloadTooLarge);
    public static Error TooManyFiles => FileError(TooManyFilesCode, "Too many images.");
    public static Error FileTypeNotAllowed => FileError(FileTypeNotAllowedCode, "Unsupported image format.");
    public static Error DuplicateFile => FileError(DuplicateFileCode, "This image was already attached.");

    private static Error Busy(string code, string description) =>
        Error.TooManyRequests(code, description, new Dictionary<string, object?> { ["retryAfter"] = 1 });

    private static ValidationError FileError(string code, string description, ErrorType type = ErrorType.Validation) =>
        new(code, description, new Dictionary<string, string[]>(StringComparer.Ordinal) { ["files[]"] = [code] }, type);
}

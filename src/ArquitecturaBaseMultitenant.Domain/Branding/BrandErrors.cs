using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Branding;

/// <summary>Errores de los colores, la letra, el logo y el ícono de la marca de una organización.</summary>
public static class BrandErrors
{
    public const string ColorInvalidCode = "Branding.Brand.ColorInvalid";
    public const string FontUnknownCode = "Branding.Brand.FontUnknown";
    public const string ImageInvalidCode = "Branding.Image.Invalid";
    public const string ImageTooLargeCode = "Branding.Image.TooLarge";
    public const string PreviousImageMissingCode = "Branding.Image.PreviousMissing";
    public const string ImageNotFoundCode = "Branding.Image.NotFound";
    public const string UploadBusyCode = "Branding.Image.UploadBusy";
    public const string UploadQueueFullCode = "Branding.Image.UploadQueueFull";

    public static readonly Error ColorInvalid = Error.Validation(ColorInvalidCode, "The color code must be a valid #RRGGBB value.");
    public static readonly Error FontUnknown = Error.Validation(FontUnknownCode, "The font is not on the supported list.");
    public static readonly Error ImageInvalid = Error.Validation(ImageInvalidCode, "The brand image is not valid.");
    public static readonly Error ImageTooLarge = Error.PayloadTooLarge(ImageTooLargeCode, "The brand image exceeds the maximum size.");
    public static readonly Error PreviousImageMissing = Error.Validation(PreviousImageMissingCode, "There is no previous image.");
    public static readonly Error ImageNotFound = Error.NotFound(ImageNotFoundCode, "The brand image was not found.");

    public static Error UploadBusy(int retryAfterSeconds) => Busy(UploadBusyCode, "An upload is already in progress.", retryAfterSeconds);
    public static Error UploadQueueFull(int retryAfterSeconds) => Busy(UploadQueueFullCode, "The upload queue is full.", retryAfterSeconds);

    private static Error Busy(string code, string description, int retryAfterSeconds) =>
        Error.TooManyRequests(code, description, new Dictionary<string, object?> { ["retryAfterSeconds"] = retryAfterSeconds });
}

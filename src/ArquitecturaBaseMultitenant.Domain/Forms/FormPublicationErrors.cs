using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores de publicar un formulario, consultar a Meta y abrir la vista oficial (E14, §4); los textos están en FormsTexts.</summary>
public static class FormPublicationErrors
{
    public const string FilesUnavailableCode = "Forms.Publication.FilesUnavailable";
    public static readonly Error FilesUnavailable = Error.ServiceUnavailable(FilesUnavailableCode, "File storage isn't set up yet.");

    public const string IncompleteCode = "Forms.Publication.Incomplete";
    public static Error Incomplete(IReadOnlyDictionary<string, string[]> errors) =>
        new ValidationError(IncompleteCode, "This is missing.", errors, ErrorType.Validation);

    public const string ChannelIssuesCode = "Forms.Publication.ChannelIssues";
    public static Error ChannelIssues(object issues) =>
        Error.Validation(ChannelIssuesCode, "WhatsApp can't show part of it.",
            new Dictionary<string, object?> { ["issues"] = issues });

    public const string InProgressCode = "Forms.Publication.InProgress";
    public const string PublicationIdKey = "publicationId";
    public static Error InProgress(Guid publicationId) =>
        Error.Conflict(InProgressCode, "A publication is in progress.",
            new Dictionary<string, object?> { [PublicationIdKey] = publicationId });

    public const string NothingToPublishCode = "Forms.Publication.NothingToPublish";
    public static readonly Error NothingToPublish = Error.Conflict(NothingToPublishCode, "There's nothing new.");

    public const string DraftChangedCode = "Forms.Publication.DraftChanged";
    public static readonly Error DraftChanged = Error.Conflict(DraftChangedCode, "The draft changed; check it.");

    public const string ChannelUnavailableCode = "Forms.Publication.ChannelUnavailable";
    public static readonly Error ChannelUnavailable = Error.ServiceUnavailable(ChannelUnavailableCode, "No number is connected.");

    public const string NotFoundCode = "Forms.Publication.NotFound";
    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "We couldn't find the publication.");

    public const string NotResolvableCode = "Forms.Publication.NotResolvable";
    public static readonly Error NotResolvable = Error.Conflict(NotResolvableCode, "It no longer needs review.");

    public const string NotDiscardableCode = "Forms.Publication.NotDiscardable";
    public static readonly Error NotDiscardable = Error.Conflict(NotDiscardableCode, "This publication can no longer be discarded.");

    public const string MetaTooManyCallsCode = "Forms.Meta.TooManyCalls";
    public const string RetryAfterKey = "retryAfter";
    public static Error MetaTooManyCalls(int retryAfterSeconds) =>
        Error.TooManyRequests(MetaTooManyCallsCode, "We asked WhatsApp too many times in a row. Try again in a moment.",
            new Dictionary<string, object?> { [RetryAfterKey] = Math.Max(1, retryAfterSeconds) });

    public const string PreviewNotAvailableCode = "Forms.Preview.NotAvailable";
    public static readonly Error PreviewNotAvailable = Error.NotFound(PreviewNotAvailableCode, "This version has no official preview.");
}

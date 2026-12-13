using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormDocumentErrors
{
    public const string NotFoundCode = "Forms.Document.NotFound";
    public static Error ReadingUnavailable => Error.Conflict("Forms.Document.ReadingUnavailable", "This document has no reading that can be used again.");
    public static Error NotFound => Error.NotFound(NotFoundCode, "The document was not found.");
    public const string DuplicateCode = "Forms.Document.Duplicate";
    public static Error Duplicate(IReadOnlyDictionary<string, object?>? metadata = null) =>
        Error.Conflict(DuplicateCode, "A matching document has already been recorded.", metadata);
    public static Error AlreadyResolved => Error.Conflict("Forms.Document.AlreadyResolved", "Already confirmed or discarded.");
    public static Error BudgetExhausted => Error.Conflict("Forms.Document.BudgetExhausted", "The authoring budget is exhausted.");
    public static Error NotDiscarded => Error.Conflict("Forms.Document.NotDiscarded", "That document isn't discarded.");
    public static Error InboxForbidden => Error.Forbidden("Forms.Document.InboxForbidden", "You don't handle the inbox it came from.");
}

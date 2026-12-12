using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormSuggestionErrors
{
    public static readonly Error Invalid = Error.Validation("Forms.Suggestions.Invalid", "Check this suggestion.");
    public static readonly Error RevisionNotFound = Error.NotFound("Forms.Suggestions.RevisionNotFound", "Suggestion revision not found.");
}

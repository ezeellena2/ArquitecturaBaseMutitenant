using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormRuleErrors
{
    public static readonly Error Invalid = Error.Validation("Forms.Rules.Invalid", "Check this part of the rule.");
    public static readonly Error TooMany = Error.Validation("Forms.Rules.TooMany", "Use up to 20 rules, with 10 conditions and 10 actions each.");
    public static readonly Error PlaceholderInvalid = Error.Validation("Forms.Rules.PlaceholderInvalid", "This question is no longer available.");
    public static readonly Error OptionUnavailable = Error.Validation("Forms.Rules.OptionUnavailable", "This option is no longer available.");
    public static readonly Error RecordsReadRequired = Error.Forbidden("Forms.Rules.RecordsReadRequired", "These rules also require the permission to view responses.");
    public static readonly Error RevisionNotFound = Error.NotFound("Forms.Rules.RevisionNotFound", "We couldn't find that revision.");
    public static readonly Error QuestionNotFound = Error.NotFound("Forms.Rules.QuestionNotFound", "We couldn't find that question.");
}

using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormProposalErrors
{
    public const string NotFoundCode = "Forms.Proposal.NotFound";
    public const string ReplacedCode = "Forms.Proposal.Replaced";
    public const string NameInUseCode = "Forms.Proposal.NameInUse";
    public const string InvalidCode = "Forms.Proposal.Invalid";
    public const string ChatUnavailableCode = "Forms.Proposal.ChatUnavailable";

    public static readonly Error ChatUnavailable = Error.Conflict(ChatUnavailableCode, "The proposal is no longer available in this conversation.");

    public static readonly Error NotFound = Error.NotFound(NotFoundCode, "That proposal is no longer available.");
    public static readonly Error Replaced = Error.Conflict(ReplacedCode, "A newer proposal replaced it.");
    public static readonly ValidationError NameInUse = new(NameInUseCode, "There's already one with that name.",
        new Dictionary<string, string[]> { ["name"] = [NameInUseCode] });
    public static ValidationError Invalid(string field) => new(InvalidCode, "The proposed value is invalid.",
        new Dictionary<string, string[]> { [field] = [InvalidCode] });
}

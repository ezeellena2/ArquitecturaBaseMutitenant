using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormApprovalErrors
{
    public static readonly Error NotFound = Error.NotFound("Forms.Approval.NotFound", "We couldn't find that approval.");
    public static readonly Error AlreadyDecided = Error.Conflict("Forms.Approval.AlreadyDecided", "Someone else already decided it.");
    public static readonly Error OwnRecord = Error.Forbidden("Forms.Approval.OwnRecord", "You can't decide a response you submitted, corrected or passed from a document.");
    public static readonly Error RoleRequired = Error.Forbidden("Forms.Approval.RoleRequired", "You don't have the role that decides it.");
    public static readonly Error ReasonRequired = Error.Validation("Forms.Approval.ReasonRequired", "Write the reason for the rejection.");
}

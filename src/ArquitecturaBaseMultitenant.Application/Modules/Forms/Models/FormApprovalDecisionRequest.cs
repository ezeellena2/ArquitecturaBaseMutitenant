namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormApprovalDecisionRequest(FormApprovalDecision? Decision, string? Reason, uint Version)
{
    public override string ToString() => nameof(FormApprovalDecisionRequest);
}

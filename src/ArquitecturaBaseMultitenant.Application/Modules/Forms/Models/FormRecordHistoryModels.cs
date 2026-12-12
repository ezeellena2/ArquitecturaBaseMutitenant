using ArquitecturaBaseMultitenant.Application.Common.Pagination;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormRecordHistoryRequest : PagedRequest;

public sealed record FormRecordHistoryRow(Guid Id, DateTime? CorrectedAtUtc, Guid? CorrectedByUserId, string? Reason, bool Superseded)
{
    public override string ToString() => nameof(FormRecordHistoryRow);
}

public sealed record FormLifecycleWorkflowRow(int PendingApprovals, bool HasWorkflow);

using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record FormWorkflowPageHttpQuery(int? Page, int? PageSize);

public sealed record FormWorkflowSearchHttpQuery(int? Page, int? PageSize, string? Search,
    [param: Microsoft.AspNetCore.Mvc.FromQuery(Name = "folderId")] Guid? FolderId = null,
    [param: Microsoft.AspNetCore.Mvc.FromQuery(Name = "withoutFolder")] bool? WithoutFolder = null);

public sealed record FormApprovalContinuationHttpQuery(string? Direction, int? Limit);

public sealed record FormRulesUpdateHttpRequest(int Revision, IReadOnlyList<FormRule> Rules)
{
    public override string ToString() => nameof(FormRulesUpdateHttpRequest);
}

public sealed record FormPdfDesignUpdateHttpRequest(int Revision, FormPdfDesign Design)
{
    public override string ToString() => nameof(FormPdfDesignUpdateHttpRequest);
}

public sealed record FormPdfDesignPreviewHttpRequest(FormPdfDesign Design)
{
    public override string ToString() => nameof(FormPdfDesignPreviewHttpRequest);
}

public sealed record FormApprovalDecisionHttpRequest(FormApprovalDecision? Decision, string? Reason, uint Version)
{
    public override string ToString() => nameof(FormApprovalDecisionHttpRequest);
}

public sealed record FormActionRetryHttpRequest(uint Version);

public sealed record FormRecordCorrectionHttpRequest(Guid VersionId, string? Answers, string? Reason, uint Version,
    [param: Microsoft.AspNetCore.Mvc.FromForm(Name = "keepFileIds[]")] IReadOnlyList<Guid>? KeepFileIds)
{
    public override string ToString() => nameof(FormRecordCorrectionHttpRequest);
}

public sealed record FormRecordVoidHttpRequest(string? Reason, uint Version)
{
    public override string ToString() => nameof(FormRecordVoidHttpRequest);
}

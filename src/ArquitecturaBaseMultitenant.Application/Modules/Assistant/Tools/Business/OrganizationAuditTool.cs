using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;

internal sealed class OrganizationAuditTool(CapabilityInvoker invoker, IOrganizationAuditService audit) : AssistantTool(invoker)
{
    public override string Key => "org_audit";
    public override Access? Access => Domain.Users.Access.Business;
    public override IReadOnlyList<string> Permissions => [Domain.Authorization.Permissions.Audit.Read];
    protected override IReadOnlyList<CapabilityParameter> Parameters => [new("cursor", "string"), new("fromUtc", "utc"), new("toUtc", "utc")];
    protected override async Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments args, CancellationToken ct)
    {
        var result = await audit.ListAsync(new ListOrganizationAuditRequest { After = args.Text("cursor"), Limit = 20, Period = "all", FromUtc = args.Instant("fromUtc"), ToUtc = args.Instant("toUtc") }, ct);
        if (result.IsFailure) return result.Error;
        var rows = result.Value.Items.Take(AssistantTechnicalLimits.QuickRows).ToArray();
        return new AssistantQuickToolData(new AssistantAuditQuickDataResponse([.. rows.Select(row =>
            new AssistantAuditRowResponse(row.Id, row.Action, row.ActorDisplayName, row.OccurredAtUtc))], result.Value.NextCursor, result.Value.HasMore))
        {
            SubjectCopies = [.. rows.Where(row => row.ActorKind == nameof(Domain.Auditing.AuditActorKind.User)
                && row.ActorId != null && row.ActorDisplayName != null).Select(row =>
                new AssistantSnapshotSubjectCopy(row.ActorId!.Value, AssistantSnapshotCopyKind.AuditActorDisplayName, row.Id))],
            SubjectLabels = [.. rows.Where(row => row.ActorKind == nameof(Domain.Auditing.AuditActorKind.User)
                && row.ActorId != null && !string.IsNullOrWhiteSpace(row.ActorDisplayName)).Select(row =>
                new Domain.Assistant.AssistantSubjectLabel(row.ActorId!.Value, row.ActorDisplayName!))],
        };
    }
}

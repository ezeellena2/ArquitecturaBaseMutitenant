using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Platform;

internal sealed class PlatformSecurityTool(CapabilityInvoker invoker, IPlatformAuditService audit) : AssistantTool(invoker)
{
    public override string Key => "platform_security";
    public override Access? Access => Domain.Users.Access.Platform;
    public override IReadOnlyList<string> Permissions => [PlatformPermissions.Audit.Read];
    protected override IReadOnlyList<CapabilityParameter> Parameters => [new("cursor", "string"), new("fromUtc", "utc"), new("toUtc", "utc")];
    protected override async Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments args, CancellationToken ct)
    {
        var result = await audit.ListAsync(new ListPlatformAuditRequest { After = args.Text("cursor"), Limit = AssistantTechnicalLimits.QuickRows, Period = "all", FromUtc = args.Instant("fromUtc"), ToUtc = args.Instant("toUtc") }, ct);
        if (result.IsFailure) return result.Error;
        var rows = result.Value.Items.Take(AssistantTechnicalLimits.QuickRows).ToArray();
        return new AssistantQuickToolData(new AssistantSecurityQuickDataResponse([.. rows.Select(row =>
            new AssistantSecurityRowResponse(row.Id, row.Action, row.Actor, row.OccurredAtUtc))], result.Value.NextCursor, result.Value.HasMore))
        {
            SubjectCopies = [.. rows.Where(row => row.AuditActorId != null).Select(row =>
                new AssistantSnapshotSubjectCopy(row.AuditActorId!.Value, AssistantSnapshotCopyKind.SecurityActorDisplayName, row.Id))],
            SubjectLabels = [.. rows.Where(row => row.AuditActorId != null && !string.IsNullOrWhiteSpace(row.Actor)).Select(row =>
                new Domain.Assistant.AssistantSubjectLabel(row.AuditActorId!.Value, row.Actor!))],
        };
    }
}

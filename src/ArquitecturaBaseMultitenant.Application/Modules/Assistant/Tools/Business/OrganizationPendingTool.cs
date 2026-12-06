using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;

internal sealed class OrganizationPendingTool(CapabilityInvoker invoker, IHomeService home, IOrganizationUserReader users,
    TimeProvider clock) : AssistantTool(invoker)
{
    public override string Key => "org_pending";
    public override Access? Access => Domain.Users.Access.Business;
    public override IReadOnlyList<string> Permissions => [];
    protected override IReadOnlyList<CapabilityParameter> Parameters => [];
    protected override async Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments args, CancellationToken ct)
    {
        var result = await home.GetAsync(ct);
        if (result.IsFailure) return result.Error;
        var pending = result.Value.Pending.Take(AssistantTechnicalLimits.QuickRows).ToArray();
        var subjects = new HashSet<Guid>();
        var labels = new List<Domain.Assistant.AssistantSubjectLabel>();
        foreach (var item in pending.Where(item => item.Subject is not null))
        {
            if (item.Area == OrganizationDomainPendingItems.Area && item.Kind == OrganizationDomainPendingItems.DomainUnverified)
                continue; // This closed source copies an organization domain, not account data.
            if (item.Area == "whatsapp" && item.Kind is "numberPaymentMissing" or "numberReconnectRequired" or "numberRestricted" or "broadcastPaused")
                continue; // Organization-owned WhatsApp Business items, not user account data (KAN-83, sin referencia entre módulos).
            if (item.Area != OrganizationUserPendingItems.Area || item.TargetId is not { } memberId ||
                item.Kind is not (OrganizationUserPendingItems.DeletionRequested or OrganizationUserPendingItems.InvitationExpired))
                return AssistantErrors.QuickQueryNotAvailable;
            var member = await users.FindByIdAsync(memberId, clock.GetUtcNow().UtcDateTime, ct);
            if (member is null) return AssistantErrors.QuickQueryNotAvailable;
            var expected = item.Kind == OrganizationUserPendingItems.DeletionRequested ? member.DisplayName : member.Email?.DisplayValue;
            if (!string.Equals(expected, item.Subject, StringComparison.Ordinal)) return AssistantErrors.QuickQueryNotAvailable;
            // TargetId is MemberId, never an inferred identity. A null UserId is an organization-owned invitation.
            if (member.UserId is { } accountId)
            {
                subjects.Add(accountId);
                if (!string.IsNullOrWhiteSpace(expected)) labels.Add(new(accountId, expected));
                if (!string.IsNullOrWhiteSpace(member.DisplayName)) labels.Add(new(accountId, member.DisplayName));
            }
        }
        return new AssistantPendingToolData([.. pending.Select(row => new AssistantPendingToolRow(row.Area, row.Kind, row.Subject, row.Urgent))], result.Value.Pending.Count > 20)
        {
            SubjectUserIds = subjects.Order().ToArray(),
            PrivacySubjectsKnown = true,
            SubjectLabels = labels,
        };
    }
}

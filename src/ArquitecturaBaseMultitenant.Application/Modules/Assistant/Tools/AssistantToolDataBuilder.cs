using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Engagement;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Auditing;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Profile;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// Arma las proyecciones cerradas de los accesos rápidos del Inicio (<see cref="Services.AssistantQuickService"/>) y convierte
/// la <see cref="CapabilityAssistantProjection"/> declarada por cada área en <see cref="AssistantCapabilityProjectionToolData"/>
/// para los turnos del Asistente (Base común de IA, E1a A5).
/// </summary>
internal static class AssistantToolDataBuilder
{
    private const int Rows = AssistantTechnicalLimits.QuickRows;

    /// <summary>Arma los datos tipados únicamente para los accesos rápidos fijos del Inicio.</summary>
    internal static Result<AssistantToolData> BuildQuick(string key, CapabilityData data) => data switch
    {
        AssistantToolData tool => tool,
        _ => key switch
        {
            OrganizationUserReadSource.Users or RoleReadSource.Members =>
                AssistantPeopleToolPage.From(Value<PagedResult<OrganizationUserResponse>>(data), row => new(row.MemberId, row.DisplayName, row.State.ToString()), row => row.UserId),
            OrganizationUserReadSource.Invitations => Invitations(Value<PagedResult<OrganizationUserResponse>>(data)),
            OrganizationAuditReadSource.Audit => Audit(Value<CursorResult<OrganizationAuditEntryResponse>>(data)),
            ProfileReadSource.Account => Account(Value<AccountLoginOverview>(data)),
            ProfileReadSource.Organizations => MyOrganizations(Value<IReadOnlyList<OrganizationSummary>>(data)),
            AssistantInteractionReadSource.Interactions =>
                new AssistantQuickToolData(new AssistantInteractionsQuickDataResponse(Value<PagedResult<ConsumerInteractionResponse>>(data))),
            PlatformOrganizationReadSource.Organizations => Organizations(Value<PagedResult<PlatformTenantResponse>>(data)),
            PlatformRecoveryReadSource.Recoveries => Recoveries(Value<PagedResult<PlatformRecoveryResponse>>(data)),
            PlatformSecurityReadSource.Security => Security(Value<PlatformAuditListResponse>(data)),
            AssistantUsageReadSource.Usage => new AssistantQuickToolData(new AssistantUsageQuickDataResponse(Value<AssistantUsagePageResponse>(data))),
            _ => AssistantErrors.QuickQueryNotAvailable,
        },
    };

    private static T Value<T>(CapabilityData data) => ((CapabilityValue<T>)data).Value;

    /// <summary>Convierte la proyección acotada de un área en datos de herramienta del turno con sus cuentas, miembros y etiquetas.</summary>
    internal static AssistantCapabilityProjectionToolData Project(CapabilityAssistantProjection projection)
    {
        var userIds = projection.SubjectUserIds
            .Concat(projection.Subjects.Where(subject => subject.Kind == CapabilitySubjectKind.Account).Select(subject => subject.Id))
            .Where(id => id != Guid.Empty)
            .Distinct()
            .Order()
            .ToArray();
        var memberIds = projection.Subjects
            .Where(subject => subject.Kind == CapabilitySubjectKind.Member && subject.Id != Guid.Empty)
            .Select(subject => subject.Id)
            .Distinct()
            .Order()
            .ToArray();
        var labels = projection.Subjects
            .Where(subject => subject.Id != Guid.Empty)
            .SelectMany(subject => subject.Labels.Select(label => new AssistantSubjectLabel(subject.Id, label)))
            .ToArray();
        return new AssistantCapabilityProjectionToolData(projection.Data, userIds)
        {
            MessageChoices = projection.Choices.Count == 0 ? null : AssistantMessageContextStorage.Distinguish(projection.Choices
                .Take(AssistantTechnicalLimits.MaxMessageChoices).Select(item => new AssistantMessageChoiceResponse(item.Id.ToString("D"), item.Label)).ToArray()),
            SubjectMemberIds = memberIds,
            SubjectLabels = labels,
        };
    }

    private static Result<AssistantToolData> Invitations(PagedResult<OrganizationUserResponse> page)
    {
        var invitations = new List<AssistantInvitationRowResponse>();
        var copies = new List<AssistantSnapshotSubjectCopy>();
        var labels = new List<AssistantSubjectLabel>();
        foreach (var row in page.Items.Take(Rows))
        {
            // State selection and invitation hydration are separate reads; a transition requires a new query.
            if (row.InvitationId is not { } id || row.InvitationExpiresAtUtc is not { } expiresAtUtc
                || row.State is not (OrganizationUserState.Invited or OrganizationUserState.Expired))
                return AssistantErrors.QuickQueryNotAvailable;
            var status = row.State == OrganizationUserState.Invited ? OrganizationUserReadSource.PendingInvitation : OrganizationUserReadSource.ExpiredInvitation;
            invitations.Add(new AssistantInvitationRowResponse(id, row.DisplayName, status, expiresAtUtc));
            if (row.UserId is { } accountId && row.DisplayName is not null)
            {
                copies.Add(new AssistantSnapshotSubjectCopy(accountId, AssistantSnapshotCopyKind.InvitationDisplayName, id));
                if (!string.IsNullOrWhiteSpace(row.DisplayName)) labels.Add(new AssistantSubjectLabel(accountId, row.DisplayName));
            }
        }
        return new AssistantQuickToolData(new AssistantInvitationsQuickDataResponse(invitations, page.TotalCount, page.HasNext))
        { SubjectCopies = copies, SubjectLabels = labels };
    }

    private static AssistantQuickToolData Audit(CursorResult<OrganizationAuditEntryResponse> page)
    {
        var rows = page.Items.Take(Rows).ToArray();
        var users = rows.Where(row => row.ActorKind == nameof(Domain.Auditing.AuditActorKind.User) && row.ActorId != null).ToArray();
        return new AssistantQuickToolData(new AssistantAuditQuickDataResponse([.. rows.Select(row =>
            new AssistantAuditRowResponse(row.Id, row.Action, row.ActorDisplayName, row.OccurredAtUtc))], page.NextCursor, page.HasMore))
        {
            SubjectCopies = [.. users.Where(row => row.ActorDisplayName != null).Select(row =>
                new AssistantSnapshotSubjectCopy(row.ActorId!.Value, AssistantSnapshotCopyKind.AuditActorDisplayName, row.Id))],
            SubjectLabels = [.. users.Where(row => !string.IsNullOrWhiteSpace(row.ActorDisplayName)).Select(row =>
                new AssistantSubjectLabel(row.ActorId!.Value, row.ActorDisplayName!))],
        };
    }

    private static AssistantQuickToolData Account(AccountLoginOverview account) =>
        new(new AssistantAccountQuickDataResponse(account.DisplayName, [.. account.Methods.Take(Rows).Select(method =>
            new AssistantMaskedLoginMethodResponse(method.Type, method.MaskedValue, method.IsVerified, method.IsAvailable))], []));

    private static AssistantQuickToolData MyOrganizations(IReadOnlyList<OrganizationSummary> organizations) =>
        new(new AssistantOrganizationsQuickDataResponse(
            [.. organizations.OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.Id).Take(Rows)
                .Select(row => new AssistantOrganizationRowResponse(row.Id, row.Name, row.Status.ToString()))],
            organizations.Count, organizations.Count > Rows));

    private static AssistantQuickToolData Organizations(PagedResult<PlatformTenantResponse> page) =>
        new(new AssistantOrganizationsQuickDataResponse([.. page.Items.Take(Rows).Select(row =>
            new AssistantOrganizationRowResponse(row.Id, row.Name, row.Status.ToString()))], page.TotalCount, page.HasNext));

    private static AssistantQuickToolData Recoveries(PagedResult<PlatformRecoveryResponse> page)
    {
        var rows = page.Items.Take(Rows).ToArray();
        return new AssistantQuickToolData(new AssistantRecoveriesQuickDataResponse([.. rows.Select(row =>
            new AssistantRecoveryRowResponse(row.Id, row.AccountName, row.Status.ToString(), row.CreatedAtUtc))], page.TotalCount, page.HasNext))
        {
            SubjectCopies = [.. rows.Where(row => row.AccountId != null && row.AccountName != null).Select(row =>
                new AssistantSnapshotSubjectCopy(row.AccountId!.Value, AssistantSnapshotCopyKind.RecoveryDisplayName, row.Id))],
            SubjectLabels = [.. rows.Where(row => row.AccountId != null && !string.IsNullOrWhiteSpace(row.AccountName)).Select(row =>
                new AssistantSubjectLabel(row.AccountId!.Value, row.AccountName!))],
        };
    }

    private static AssistantQuickToolData Security(PlatformAuditListResponse page)
    {
        var rows = page.Items.Take(Rows).ToArray();
        return new AssistantQuickToolData(new AssistantSecurityQuickDataResponse([.. rows.Select(row =>
            new AssistantSecurityRowResponse(row.Id, row.Action, row.Actor, row.OccurredAtUtc))], page.NextCursor, page.HasMore))
        {
            SubjectCopies = [.. rows.Where(row => row.AuditActorId != null).Select(row =>
                new AssistantSnapshotSubjectCopy(row.AuditActorId!.Value, AssistantSnapshotCopyKind.SecurityActorDisplayName, row.Id))],
            SubjectLabels = [.. rows.Where(row => row.AuditActorId != null && !string.IsNullOrWhiteSpace(row.Actor)).Select(row =>
                new AssistantSubjectLabel(row.AuditActorId!.Value, row.Actor!))],
        };
    }
}

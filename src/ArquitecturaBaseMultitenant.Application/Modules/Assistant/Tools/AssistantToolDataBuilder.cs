using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Models.Engagement;
using ArquitecturaBaseMultitenant.Application.Models.Home;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Profile;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Auditing;
using ArquitecturaBaseMultitenant.Application.Services.Companies;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Profile;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// Arma lo que ve el modelo con lo que devolvió una lectura del catálogo (ADR 0074): como mucho
/// <see cref="AssistantTechnicalLimits.QuickRows"/> filas, sin más campos que la tarjeta, y la copia y la etiqueta de cada
/// persona con cuenta, que la instantánea borra si esa cuenta pide la baja. La lectura la hizo su <c>ReadSource</c>; acá solo
/// se recorta y se anota. Una lectura del propio Asistente ya devuelve su <see cref="AssistantToolData"/>.
/// </summary>
internal sealed class AssistantToolDataBuilder(IOrganizationUserReader users, TimeProvider clock)
{
    private const int Rows = AssistantTechnicalLimits.QuickRows;

    internal async Task<Result<AssistantToolData>> BuildAsync(string key, CapabilityData data, CancellationToken ct) => data switch
    {
        AssistantToolData tool => tool,
        { AssistantProjection: { } projection } => Project(projection),
        _ => key switch
        {
            OrganizationUserReadSource.Users or OrganizationUserReadSource.FindPerson or RoleReadSource.Members =>
                AssistantPeopleToolPage.From(Value<PagedResult<OrganizationUserResponse>>(data), row => new(row.MemberId, row.DisplayName, row.State.ToString()), row => row.UserId),
            OrganizationUserReadSource.Invitations => Invitations(Value<PagedResult<OrganizationUserResponse>>(data)),
            OrganizationUserReadSource.Pending => await PendingAsync(Value<IReadOnlyList<PendingItem>>(data), ct),
            RoleReadSource.Roles => Roles(Value<PagedResult<RoleResponse>>(data)),
            CompanyReadSource.Companies => Companies(Value<PagedResult<CompanyResponse>>(data)),
            CompanyReadSource.Members =>
                AssistantPeopleToolPage.From(Value<PagedResult<CompanyMemberResponse>>(data), row => new(row.MemberId, row.DisplayName, row.State.ToString()), row => row.UserId),
            OrganizationAuditReadSource.Audit => Audit(Value<CursorResult<OrganizationAuditEntryResponse>>(data)),
            ProfileReadSource.Account => Account(Value<AccountLoginOverview>(data)),
            ProfileReadSource.Organizations => MyOrganizations(Value<IReadOnlyList<OrganizationSummary>>(data)),
            AssistantInteractionReadSource.Interactions =>
                new AssistantQuickToolData(new AssistantInteractionsQuickDataResponse(Value<PagedResult<ConsumerInteractionResponse>>(data))),
            PlatformOrganizationReadSource.Organizations or PlatformOrganizationReadSource.Find => Organizations(Value<PagedResult<PlatformTenantResponse>>(data)),
            PlatformAccountReadSource.Accounts =>
                AssistantPeopleToolPage.From(Value<PagedResult<PlatformAccountResponse>>(data), row => new(row.Id, row.DisplayName, row.State.ToString()), row => row.Id),
            PlatformRecoveryReadSource.Recoveries => Recoveries(Value<PagedResult<PlatformRecoveryResponse>>(data)),
            PlatformSecurityReadSource.Security => Security(Value<PlatformAuditListResponse>(data)),
            AssistantUsageReadSource.Usage => new AssistantQuickToolData(new AssistantUsageQuickDataResponse(Value<AssistantUsagePageResponse>(data))),
            // Una lectura sin proyección del Asistente no llega al modelo: falla cerrada.
            _ => AssistantErrors.QuickQueryNotAvailable,
        },
    };

    private static T Value<T>(CapabilityData data) => ((CapabilityValue<T>)data).Value;

    private static AssistantCapabilityProjectionToolData Project(CapabilityAssistantProjection projection)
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

    private async Task<Result<AssistantToolData>> PendingAsync(IReadOnlyList<PendingItem> all, CancellationToken ct)
    {
        var pending = all.Take(Rows).ToArray();
        var subjects = new HashSet<Guid>();
        var labels = new List<AssistantSubjectLabel>();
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
        return new AssistantPendingToolData([.. pending.Select(row => new AssistantPendingToolRow(row.Area, row.Kind, row.Subject, row.Urgent))], all.Count > Rows)
        {
            SubjectUserIds = subjects.Order().ToArray(),
            PrivacySubjectsKnown = true,
            SubjectLabels = labels,
        };
    }

    private static AssistantRolesToolData Roles(PagedResult<RoleResponse> page) =>
        new([.. page.Items.Take(Rows).Select(role => new AssistantRoleToolRow(role.Id, role.Name, role.Scope.ToString(), role.CompanyId, role.Permissions))],
            page.TotalCount, page.HasNext);

    private static AssistantCompaniesToolData Companies(PagedResult<CompanyResponse> page) =>
        new([.. page.Items.Take(Rows).Select(row => new AssistantCompanyToolRow(row.Id, row.Name, row.Status.ToString(), row.MemberCount))],
            page.TotalCount, page.HasNext);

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

using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Home;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

/// <summary>
/// Las lecturas de Usuarios (ADR 0074): la lista, la ficha de una persona, buscar una persona, las invitaciones y «Para resolver»,
/// con el mismo <see cref="IOrganizationUserService"/> y el mismo <see cref="IHomeService"/> de sus pantallas. Devuelven el modelo
/// de la pantalla sin recortar y la <see cref="CapabilityAssistantProjection"/> acotada con sujetos anotados y sin teléfonos.
/// </summary>
internal sealed class OrganizationUserReadSource(IOrganizationUserService users, IHomeService home,
    IOrganizationUserReader userReader, TimeProvider clock) : IReadCapabilitySource
{
    internal const string Users = "org_users";
    internal const string User = "org_user";
    internal const string FindPerson = "org_find_person";
    internal const string Invitations = "org_invitations";
    internal const string Pending = "org_pending";

    /// <summary>Los dos estados de una invitación que se pueden pedir, por su nombre en la herramienta.</summary>
    internal const string PendingInvitation = "Pending";
    internal const string ExpiredInvitation = "Expired";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Users, 1, Access.Business, [Permissions.Users.Read], null,
            [new("status", "string", Values: Enum.GetNames<OrganizationUserState>()), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/users/paged"],
            Screen = "business.users",
        },
        new(User, 1, Access.Business, [Permissions.Users.Read], null,
            [new("memberId", "uuid", true)])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/users/{memberId}"],
            Screen = "business.users.detail",
        },
        new(FindPerson, 1, Access.Business, [Permissions.Users.Read], null,
            [new("search", "string", true), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/users/paged"],
            Screen = "business.users",
        },
        new(Invitations, 1, Access.Business, [Permissions.Users.Read], null,
            [new("status", "string", true, [PendingInvitation, ExpiredInvitation]), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/users/paged"],
            Screen = "business.users",
        },
        new(Pending, 1, Access.Business, [], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/home"],
            Screen = null,
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Users => await ListUsersAsync(new() { State = arguments.EnumValue<OrganizationUserState>("status"), Page = arguments.Page, PageSize = arguments.PageSize }, cancellationToken),
            User => await GetUserAsync(arguments.Id("memberId")!.Value, cancellationToken),
            FindPerson => await ListUsersAsync(new() { Search = arguments.Text("search"), Page = arguments.Page, PageSize = arguments.PageSize }, cancellationToken),
            Invitations => await ListInvitationsAsync(new()
            {
                State = arguments.Text("status") == PendingInvitation ? OrganizationUserState.Invited : OrganizationUserState.Expired,
                Page = arguments.Page,
                PageSize = arguments.PageSize,
            }, cancellationToken),
            Pending => await PendingAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Users capability."),
        };
    }

    private async Task<Result<CapabilityData>> GetUserAsync(Guid memberId, CancellationToken ct)
    {
        var result = await users.GetAsync(memberId, ct);
        if (result.IsFailure) return result.Error;
        var row = result.Value;
        var data = new
        {
            row.MemberId,
            DisplayName = PhoneNamePolicy.Visible(row.DisplayName),
            InvitedByPhone = InvitedByPhone(row),
            Email = row.Email?.DisplayValue,
            State = row.State.ToString(),
            Roles = ProjectRoles(row.Roles),
            Companies = ProjectCompanies(row.Companies),
            row.InvitationExpiresAtUtc,
            row.DeletionScheduledForUtc,
            Partial = false,
        };
        return CapabilityValue.Of(row, new CapabilityAssistantProjection(data, [.. SubjectsOf(row)]));
    }

    private async Task<Result<CapabilityData>> ListUsersAsync(ListOrganizationUsersRequest request, CancellationToken ct)
    {
        var result = await users.ListAsync(request, ct);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value, ProjectUsers(result.Value));
    }

    private async Task<Result<CapabilityData>> ListInvitationsAsync(ListOrganizationUsersRequest request, CancellationToken ct)
    {
        var result = await users.ListAsync(request, ct);
        if (result.IsFailure) return result.Error;
        var page = result.Value;
        var rows = page.Items.Take(CapabilityLimits.PageRows).ToArray();
        var items = new List<object>(rows.Length);
        var subjects = new List<CapabilitySubject>();
        foreach (var row in rows)
        {
            if (row.InvitationId is null || row.InvitationExpiresAtUtc is not { } expiresAtUtc
                || row.State is not (OrganizationUserState.Invited or OrganizationUserState.Expired))
                return CapabilityErrors.NotAvailable;
            var status = row.State == OrganizationUserState.Invited ? PendingInvitation : ExpiredInvitation;
            items.Add(new
            {
                row.MemberId,
                DisplayName = PhoneNamePolicy.VisibleBesideEmail(row.DisplayName, row.Email?.DisplayValue),
                InvitedByPhone = InvitedByPhone(row) ? true : (bool?)null,
                Email = row.Email?.DisplayValue,
                Status = status,
                ExpiresAtUtc = expiresAtUtc,
                Roles = ProjectRowRoles(row.Roles),
                Companies = ProjectCompanies(row.Companies),
            });
            subjects.AddRange(SubjectsOf(row));
        }
        return CapabilityValue.Of(page, new CapabilityAssistantProjection(
            new { Items = items, page.TotalCount, page.HasNext, Partial = false }, subjects));
    }

    private async Task<Result<CapabilityData>> PendingAsync(CancellationToken ct)
    {
        var result = await home.GetAsync(ct);
        if (result.IsFailure) return result.Error;
        var all = result.Value.Pending;
        var pending = all.Take(CapabilityLimits.PageRows).ToArray();
        var subjects = new List<CapabilitySubject>();
        // Lo de otra área que nombra a alguien va sin decir a quién: es algo por resolver y no se puede saltear.
        var unnamed = new HashSet<PendingItem>(ReferenceEqualityComparer.Instance);
        foreach (var item in pending.Where(item => item.Subject is not null))
        {
            if (item.Area == OrganizationDomainPendingItems.Area && item.Kind == OrganizationDomainPendingItems.DomainUnverified)
                continue; // Dominio de la organización, no dato personal de una cuenta.
            if (item.Area == "whatsapp" && item.Kind is "numberPaymentMissing" or "numberReconnectRequired" or "numberRestricted" or "broadcastPaused")
                continue; // Pendientes de WhatsApp Business de la organización (KAN-83, sin referencia entre módulos).
            if (item.Area != OrganizationUserPendingItems.Area || item.TargetId is not { } memberId ||
                item.Kind is not (OrganizationUserPendingItems.DeletionRequested or OrganizationUserPendingItems.InvitationExpired))
            {
                unnamed.Add(item);
                continue;
            }
            var member = await userReader.FindByIdAsync(memberId, clock.GetUtcNow().UtcDateTime, ct);
            if (member is null) return CapabilityErrors.NotAvailable;
            var expected = item.Kind == OrganizationUserPendingItems.DeletionRequested ? member.DisplayName : member.Email?.DisplayValue;
            if (!string.Equals(expected, item.Subject, StringComparison.Ordinal)) return CapabilityErrors.NotAvailable;
            var (subject, name) = (PhoneNamePolicy.Visible(expected), PhoneNamePolicy.Visible(member.DisplayName));
            if (member.UserId is { } accountId)
                subjects.Add(CapabilitySubject.Account(accountId, subject, name));
            if (member.UserId is null || item.Kind == OrganizationUserPendingItems.InvitationExpired)
                subjects.Add(CapabilitySubject.Member(memberId, subject, name));
        }
        var data = new
        {
            Pending = pending.Select(row => new
            {
                row.Area,
                row.Kind,
                Subject = unnamed.Contains(row) ? null : VisibleSubject(row),
                row.Urgent,
            }).ToArray(),
            HasMore = all.Count > CapabilityLimits.PageRows,
            Partial = unnamed.Count > 0,
        };
        return CapabilityValue.Of(all, new CapabilityAssistantProjection(data, subjects)
        {
            PendingItems = [.. pending.Select(row => new PendingItem(row.Area, row.Kind, null, false, null, null,
                row.TargetId, row.CompanyId))],
        });
    }

    internal static CapabilityAssistantProjection ProjectUsers(PagedResult<OrganizationUserResponse> page)
    {
        var rows = page.Items.Take(CapabilityLimits.PageRows).ToArray();
        var data = new
        {
            Items = rows.Select(row => new
            {
                row.MemberId,
                DisplayName = PhoneNamePolicy.VisibleBesideEmail(row.DisplayName, row.Email?.DisplayValue),
                InvitedByPhone = InvitedByPhone(row) ? true : (bool?)null,
                Email = row.Email?.DisplayValue,
                State = row.State.ToString(),
                Roles = ProjectRowRoles(row.Roles),
                Companies = ProjectCompanies(row.Companies),
            }).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        };
        return new CapabilityAssistantProjection(data, [.. rows.SelectMany(SubjectsOf)]);
    }

    private static IEnumerable<CapabilitySubject> SubjectsOf(OrganizationUserResponse row)
    {
        var email = row.Email?.DisplayValue;
        var name = PhoneNamePolicy.Visible(row.DisplayName);
        if (row.UserId is { } accountId)
            yield return CapabilitySubject.Account(accountId, name, email);
        if (row.UserId is null || row.State is OrganizationUserState.Invited or OrganizationUserState.Expired)
            yield return CapabilitySubject.Member(row.MemberId, name, email);
    }

    private static bool InvitedByPhone(OrganizationUserResponse row) =>
        row.State is OrganizationUserState.Invited or OrganizationUserState.Expired && PhoneNamePolicy.IsPhone(row.DisplayName);

    // El número de WhatsApp de la organización sí se nombra: no es de una persona y es justo lo que hay que resolver.
    private static string? VisibleSubject(PendingItem item) =>
        item is { Area: OrganizationUserPendingItems.Area, Subject: { } subject } ? PhoneNamePolicy.Visible(subject) : item.Subject;

    private static object[] ProjectRoles(IReadOnlyList<OrganizationUserRoleRow> roles) =>
        [.. roles.Select(role => new { role.Id, role.Name, Scope = role.Scope.ToString(), role.CompanyId })];

    // En una lista, sin lo que se repite en cada fila: estos roles son siempre de toda la organización, y los de una empresa van en ella.
    private static object[] ProjectRowRoles(IReadOnlyList<OrganizationUserRoleRow> roles) =>
        [.. roles.Select(role => new { role.Id, role.Name })];

    private static object[] ProjectCompanies(IReadOnlyList<OrganizationUserCompanyRow> companies) =>
        [.. companies.Select(company => new
        {
            company.CompanyId,
            company.CompanyName,
            Status = company.Status.ToString(),
            Roles = company.Roles.Select(role => new { role.Id, role.Name }).ToArray(),
        })];
}

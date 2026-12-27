using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Roles;

/// <summary>
/// Las lecturas de Roles (ADR 0074): los roles, uno solo o los de una empresa, y las personas de un rol, con el mismo
/// <see cref="IRoleService"/> y <see cref="IOrganizationUserService"/> de sus pantallas.
/// </summary>
internal sealed class RoleReadSource(IRoleService roles, IOrganizationUserService users) : IReadCapabilitySource
{
    internal const string Roles = "org_roles";
    internal const string Members = "org_role_members";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Roles, 1, Access.Business, [Permissions.Roles.Read], null,
            [new("roleId", "uuid"), new("companyId", "uuid"), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/roles/paged", "GET api/roles/{id}"],
            Screen = "business.roles",
        },
        new(Members, 1, Access.Business, [Permissions.Roles.Read, Permissions.Users.Read], null,
            [new("roleId", "uuid", true), CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/roles/{id}", "GET api/users/paged"],
            Screen = "business.roles.detail",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        return capability.Key switch
        {
            Roles => arguments.Id("roleId") is { } roleId
                ? await RoleAsync(roleId, arguments.Id("companyId"), cancellationToken)
                : await ListAsync(arguments, cancellationToken),
            Members => await MembersAsync(arguments, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not a Roles capability."),
        };
    }

    /// <summary>Un rol: con una empresa, solo si es de esa empresa o de todas, y si quien pregunta ve los roles de esa empresa.</summary>
    private async Task<Result<CapabilityData>> RoleAsync(Guid roleId, Guid? companyId, CancellationToken ct)
    {
        var result = await roles.GetAsync(roleId, ct);
        if (result.IsFailure) return result.Error;
        if (companyId is { } company)
        {
            if (result.Value.Scope == RoleScope.Organization
                || result.Value.Scope == RoleScope.SpecificCompany && result.Value.CompanyId != company)
                return RoleErrors.NotFound;
            var page = await roles.ListForCompanyAsync(company, new ListRolesRequest { Page = 1, PageSize = CapabilityLimits.PageRows }, ct);
            if (page.IsFailure) return page.Error;
        }
        var single = new PagedResult<RoleResponse>([result.Value], 1, 1, 1);
        return CapabilityValue.Of(single, ProjectRoles(single));
    }

    private async Task<Result<CapabilityData>> ListAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var request = new ListRolesRequest { CompanyId = arguments.Id("companyId"), Page = arguments.Page, PageSize = arguments.PageSize };
        var result = arguments.Id("companyId") is { } companyId
            ? await roles.ListForCompanyAsync(companyId, request, ct) : await roles.ListAsync(request, ct);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value, ProjectRoles(result.Value));
    }

    private async Task<Result<CapabilityData>> MembersAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var roleId = arguments.Id("roleId")!.Value;
        var role = await roles.GetAsync(roleId, ct);
        if (role.IsFailure) return role.Error;
        var result = await users.ListAsync(new ListOrganizationUsersRequest { RoleId = roleId, Page = arguments.Page, PageSize = arguments.PageSize }, ct);
        return result.IsFailure ? result.Error : CapabilityValue.Of(result.Value, OrganizationUserReadSource.ProjectUsers(result.Value));
    }

    private static CapabilityAssistantProjection ProjectRoles(PagedResult<RoleResponse> page) =>
        new(new
        {
            Items = page.Items.Take(CapabilityLimits.PageRows).Select(role => new
            {
                role.Id,
                role.Name,
                Scope = role.Scope.ToString(),
                role.CompanyId,
                role.Permissions,
            }).ToArray(),
            page.TotalCount,
            page.HasNext,
            Partial = false,
        }, Array.Empty<CapabilitySubject>());
}

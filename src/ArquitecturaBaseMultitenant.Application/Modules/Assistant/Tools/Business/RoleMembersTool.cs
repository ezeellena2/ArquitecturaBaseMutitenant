using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;

internal sealed class RoleMembersTool(CapabilityInvoker invoker, IRoleService roles, IOrganizationUserService users) : AssistantTool(invoker)
{
    public override string Key => "org_role_members";
    public override Access? Access => Domain.Users.Access.Business;
    public override IReadOnlyList<string> Permissions => [Domain.Authorization.Permissions.Roles.Read, Domain.Authorization.Permissions.Users.Read];
    protected override IReadOnlyList<CapabilityParameter> Parameters => [new("roleId", "uuid", true), Page, PageSize];
    protected override async Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments args, CancellationToken ct)
    {
        var roleId = args.Id("roleId")!.Value;
        var role = await roles.GetAsync(roleId, ct);
        if (role.IsFailure) return role.Error;
        var result = await users.ListAsync(new ListOrganizationUsersRequest { RoleId = roleId, Page = args.Page, PageSize = args.PageSize }, ct);
        return AssistantPeopleToolPage.From(result, row => new(row.MemberId, row.DisplayName, row.State.ToString()), row => row.UserId);
    }
}

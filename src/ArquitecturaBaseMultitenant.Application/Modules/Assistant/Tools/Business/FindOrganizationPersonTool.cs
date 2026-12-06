using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;

internal sealed class FindOrganizationPersonTool(CapabilityInvoker invoker, IOrganizationUserService users) : AssistantTool(invoker)
{
    public override string Key => "org_find_person";
    public override Access? Access => Domain.Users.Access.Business;
    public override IReadOnlyList<string> Permissions => [Domain.Authorization.Permissions.Users.Read];
    protected override IReadOnlyList<CapabilityParameter> Parameters => [new("search", "string", true), Page, PageSize];
    protected override async Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments args, CancellationToken ct)
    {
        var result = await users.ListAsync(new ListOrganizationUsersRequest { Search = args.Text("search"), Page = args.Page, PageSize = args.PageSize }, ct);
        return AssistantPeopleToolPage.From(result, row => new(row.MemberId, row.DisplayName, row.State.ToString()), row => row.UserId);
    }
}

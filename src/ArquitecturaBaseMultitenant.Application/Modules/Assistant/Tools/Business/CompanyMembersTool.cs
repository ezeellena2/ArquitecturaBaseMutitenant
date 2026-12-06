using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;

internal sealed class CompanyMembersTool(CapabilityInvoker invoker, ICompanyMembershipService members) : AssistantTool(invoker)
{
    public override string Key => "org_company_members";
    public override Access? Access => Domain.Users.Access.Business;
    public override IReadOnlyList<string> Permissions => [Domain.Authorization.Permissions.Company.Members.Read];
    protected override IReadOnlyList<CapabilityParameter> Parameters => [new("companyId", "uuid", true), new("status", "string", Values: Enum.GetNames<CompanyMemberState>()), Page, PageSize];
    protected override async Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments args, CancellationToken ct)
    {
        var result = await members.ListAsync(args.Id("companyId")!.Value, new ListCompanyMembersRequest { State = args.EnumValue<CompanyMemberState>("status"), Page = args.Page, PageSize = args.PageSize }, ct);
        return AssistantPeopleToolPage.From(result, row => new(row.MemberId, row.DisplayName, row.State.ToString()), row => row.UserId);
    }
}

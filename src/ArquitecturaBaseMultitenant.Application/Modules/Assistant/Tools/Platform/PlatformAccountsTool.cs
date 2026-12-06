using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Platform;

internal sealed class PlatformAccountsTool(CapabilityInvoker invoker, IPlatformAccountService accounts) : AssistantTool(invoker)
{
    public override string Key => "platform_accounts";
    public override Access? Access => Domain.Users.Access.Platform;
    public override IReadOnlyList<string> Permissions => [PlatformPermissions.Accounts.Read];
    protected override IReadOnlyList<CapabilityParameter> Parameters => [new("status", "string", Values: Enum.GetNames<PlatformAccountState>()), new("search", "string"), Page, PageSize];
    protected override async Task<Result<AssistantToolData>> ExecuteCoreAsync(CapabilityArguments args, CancellationToken ct)
    {
        var result = await accounts.ListAsync(new ListPlatformAccountsRequest { State = args.EnumValue<PlatformAccountState>("status"), Search = args.Text("search"), Page = args.Page, PageSize = args.PageSize }, ct);
        return AssistantPeopleToolPage.From(result, row => new(row.Id, row.DisplayName, row.State.ToString()), row => row.Id);
    }
}

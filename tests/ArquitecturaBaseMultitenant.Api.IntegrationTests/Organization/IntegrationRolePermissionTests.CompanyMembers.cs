using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

public sealed partial class IntegrationRolePermissionTests
{
    [Fact]
    public async Task Company_choices_never_include_a_third_company_without_a_grant()
    {
        using var owner = CreateClient();
        var tenantId = await StartOrganizationAsync(owner, "Elección de empresa");
        await EnableAsync(tenantId);
        var north = await OrganizationJourney.CreateCompanyAsync(owner, "Delta Norte", Ct);
        var south = await OrganizationJourney.CreateCompanyAsync(owner, "Delta Sur", Ct);
        var other = await OrganizationJourney.CreateCompanyAsync(owner, "Omega", Ct);
        var role = await CreateRoleAsync(owner, "Leer personas", RoleScope.AnyCompany, [Permissions.Company.Members.Read]);
        async Task<string> IssueAsync(string name, params Guid[] ids)
        {
            var roles = ids.Select(id => new { roleId = role, companyId = id }).ToArray();
            using var response = await AccountJourney.PostAsync(owner, Organization, new { name, expiresInDays = 90, roles }, Ct);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("secret").GetString()!;
        }

        using var mcp = CreateClient();
        const string tool = "org_company_members_v1";
        var page = new { page = 1, pageSize = 20 };
        var one = await IssueAsync("Una empresa", north);
        var inferred = await McpTestData.ReadAsync(mcp, one, tool, page);
        var explicitNorth = await McpTestData.ReadAsync(mcp, one, tool, new { page.page, page.pageSize, companyId = north });
        Assert.True(JsonElement.DeepEquals(inferred, explicitNorth));
        var both = await IssueAsync("Dos empresas", north, south);
        var error = await McpTestData.RejectedAsync(mcp, both, tool, page, "Capability.CompanyRequired");
        var choices = error.GetProperty("choices").EnumerateArray().ToArray();
        Assert.Equal([north, south], choices.Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal(["Delta Norte", "Delta Sur"], choices.Select(item => item.GetProperty("label").GetString()));
        var denied = await McpTestData.RejectedAsync(mcp, both, tool, new { page.page, page.pageSize, companyId = other },
            Domain.Tenancy.CompanyErrors.NotFoundCode);
        Assert.False(denied.TryGetProperty("choices", out _));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Company_members_tool_uses_the_integration_organization_invitation_permission(bool canInvite)
    {
        using var owner = CreateClient();
        var tenantId = await StartOrganizationAsync(owner, "Invitaciones de empresas por MCP");
        await EnableAsync(tenantId);
        var north = await OrganizationJourney.CreateCompanyAsync(owner, "Norte", Ct);
        var south = await OrganizationJourney.CreateCompanyAsync(owner, "Sur", Ct);
        var reader = await CreateRoleAsync(owner, "Lee miembros", RoleScope.AnyCompany, [Permissions.Company.Members.Read]);
        var invite = await CreateRoleAsync(owner, "Invita personas", RoleScope.Organization, [Permissions.Users.Invite]);
        var northInvite = new { companyId = north, roleIds = new[] { reader } };
        var southInvite = new { companyId = south, roleIds = new[] { reader } };
        var onlyNorth = $"solo-norte-{Guid.NewGuid():N}@example.test";
        var acrossCompanies = $"norte-y-sur-{Guid.NewGuid():N}@example.test";
        await OrganizationJourney.InviteExpiredAsync(Fixture, owner, tenantId, onlyNorth, Ct, [northInvite]);
        await OrganizationJourney.InviteExpiredAsync(Fixture, owner, tenantId, acrossCompanies, Ct, [northInvite, southInvite]);
        var assignments = new List<object> { new { roleId = reader, companyId = north } };
        if (canInvite) assignments.Add(new { roleId = invite });
        using var created = await AccountJourney.PostAsync(owner, Organization, new { name = "Agente", expiresInDays = 90, roles = assignments }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var credential = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);

        using var mcp = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "tools/call",
                @params = new { name = "org_company_members_v1", arguments = new { companyId = north, status = "Expired", page = 1, pageSize = 20 } },
            }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential.GetProperty("secret").GetString());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var response = await mcp.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var message = await response.Content.ReadAsStringAsync(Ct);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            message = message.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Single(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        using var reply = JsonDocument.Parse(message);
        Assert.True(reply.RootElement.TryGetProperty("result", out var result), message);
        Assert.False(result.TryGetProperty("isError", out var error) && error.GetBoolean(), result.GetRawText());
        var members = result.GetProperty("structuredContent").GetProperty("value").GetProperty("items")
            .EnumerateArray().Select(item => item.GetProperty("email").GetString()).ToArray();
        Assert.Contains(onlyNorth, members);
        Assert.Equal(canInvite, members.Contains(acrossCompanies, StringComparer.Ordinal));
    }
}

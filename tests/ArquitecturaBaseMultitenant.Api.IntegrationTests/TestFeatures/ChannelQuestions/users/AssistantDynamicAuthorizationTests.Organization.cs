using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Preguntas de Usuarios, Roles y Auditoría con los permisos de la cuenta y los de cada integración por separado.</summary>
public sealed partial class AssistantDynamicAuthorizationTests
{
    [Fact]
    public async Task A_specific_catalog_question_explains_a_missing_permission_or_module_without_listing_restricted_operations()
    {
        var fixture = await BusinessActorAsync(Permissions.Roles.Read);
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(fixture.UserId, Access.Business)))));
        using var scope = app.Services.CreateScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(fixture.TenantId, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(provider);
        var tool = Tool(provider, "assistant_catalog");
        var denied = await ExplanationAsync("¿Quién cambió los roles esta semana?");
        Assert.Contains("Ver la auditoría", denied, StringComparison.Ordinal);
        var disabled = await ExplanationAsync("¿Qué formularios están publicados hoy?");
        Assert.Contains("Formularios", disabled, StringComparison.Ordinal);
        Assert.Contains("Administrar módulos", disabled, StringComparison.Ordinal);
        var unavailable = await ExplanationAsync("plataforma999");
        Assert.DoesNotContain("auditoría de plataforma", unavailable, StringComparison.OrdinalIgnoreCase);

        async Task<string> ExplanationAsync(string search)
        {
            var result = await tool.ExecuteAsync(Args(new { search, page = 1, pageSize = 10 }), Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
            var data = Assert.IsType<AssistantCapabilityProjectionToolData>(result.Value);
            var answer = JsonSerializer.SerializeToElement(data.Data, JsonSerializerOptions.Web);
            Assert.Empty(answer.GetProperty("items").EnumerateArray());
            Assert.DoesNotContain("org_audit", answer.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain("platform_", answer.GetRawText(), StringComparison.Ordinal);
            return answer.GetProperty("explanation").GetString()!;
        }
    }

    [Fact]
    public async Task Organization_questions_share_their_sources_but_not_the_permissions_of_the_person_who_created_the_credential()
    {
        using var owner = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "Delta consultas", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenant);
        await AssistantTestData.EnableAsync(factory, tenant);
        await McpTestData.EnableAsync(factory, tenant);
        var bruno = await OrganizationJourney.AddNamedMemberAsync(factory, tenant, "Bruno Díaz", Ct);
        var expired = $"marta-{Guid.NewGuid():N}@example.test";
        await OrganizationJourney.InviteExpiredAsync(factory, owner, tenant, expired, Ct);
        var token = await McpTestData.IssueAsync(owner, Permissions.Users.Read, Permissions.Roles.Read,
            Permissions.Users.Invite, Permissions.Users.Manage, Permissions.Audit.Read);
        var limited = await McpTestData.IssueAsync(owner, Permissions.Roles.Read);
        using var mcp = McpTestData.Client(factory);
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(account.UserId, Access.Business)))));
        using var scope = app.Services.CreateScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(provider);
        var tools = await provider.GetRequiredService<AssistantToolCatalog>().ListAsync(Ct);
        var roles = await provider.GetRequiredService<IRoleService>().ListAsync(
            new ListRolesRequest { SystemRoleKey = SystemRoles.TenantAdmin, PageSize = 20 }, Ct);
        var roleId = Assert.Single(roles.Value.Items).Id;
        var names = await McpTestData.ToolsAsync(mcp, token);
        var reduced = await McpTestData.ToolsAsync(mcp, limited);
        var unknown = (await McpTestData.CallAsync(mcp, limited, "unknown_v1", new { })).GetProperty("error");
        foreach (var name in new[] { "org_role_members_v1", "org_invitations_v1", "org_user_v1", "members_v1",
            "users_invite_v1", "users_remove_v1", "org_audit_v1" })
        {
            Assert.Contains(name, names);
            Assert.DoesNotContain(name, reduced);
            var error = (await McpTestData.CallAsync(mcp, limited, name, new { })).GetProperty("error");
            Assert.Equal(unknown.GetProperty("code").GetInt32(), error.GetProperty("code").GetInt32());
            Assert.Equal(unknown.GetProperty("message").GetString(), error.GetProperty("message").GetString());
        }
        Assert.DoesNotContain("platform_organizations_v1", names);
        Assert.DoesNotContain(tools, item => item.Key == "platform_organizations");
        await CheckAsync("org_role_members", new { roleId, page = 1, pageSize = 10 }, account.Email.DisplayValue);
        await CheckAsync("org_invitations", new { status = "Expired", page = 1, pageSize = 10 }, expired);
        await CheckAsync("org_user", new { memberId = bruno }, "Bruno");
        await CheckAsync("org_roles", new { roleId, page = 1, pageSize = 10 }, Permissions.Users.Read);
        await CheckAsync("org_audit", new { }, "actorDisplayName");
        var topic = new { topicKey = "business.users" };
        var help = await Assert.Single(tools, item => item.Key == "help_article").ExecuteAsync(Args(topic), Ct);
        var article = Assert.Single(Assert.IsType<AssistantHelpToolData>(help.Value).Articles);
        Assert.Contains("Invitar usuario", JsonSerializer.Serialize(article), StringComparison.Ordinal);
        var guide = await McpTestData.ReadAsync(mcp, token, "org_help_v1", topic);
        Assert.Contains("Invitar usuario", guide.GetRawText(), StringComparison.Ordinal);
        var report = await McpTestData.ReadAsync(mcp, token, "members_v1", new { metrics = new[] { new { key = "count" } } });
        Assert.Contains("count", report.GetRawText(), StringComparison.OrdinalIgnoreCase);

        async Task CheckAsync(string key, object arguments, string expected)
        {
            var read = await Assert.Single(tools, item => item.Key == key).ExecuteAsync(Args(arguments), Ct);
            Assert.True(read.IsSuccess, read.Error.Code);
            var data = Assert.IsType<AssistantCapabilityProjectionToolData>(read.Value);
            Assert.Contains(expected, JsonSerializer.Serialize(data.Data), StringComparison.OrdinalIgnoreCase);
            var result = await McpTestData.ReadAsync(mcp, token, key + "_v1", arguments);
            Assert.Contains(expected, result.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }
    }
}

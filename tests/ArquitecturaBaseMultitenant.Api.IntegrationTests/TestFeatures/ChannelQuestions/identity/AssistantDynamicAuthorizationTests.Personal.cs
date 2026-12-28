using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Una consulta personal agregada solo en el área se puede usar en la app y nunca con una credencial MCP.</summary>
public sealed partial class AssistantDynamicAuthorizationTests
{
    [Fact]
    public async Task Personal_questions_are_available_to_the_owner_and_indistinguishable_from_unknown_tools_over_mcp()
    {
        using var owner = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var personal = await AssistantTestData.ActiveTenantAsync(owner);
        var org = await OrganizationJourney.StageAsync(factory, account, "Delta personal", Ct);
        await McpTestData.EnableAsync(factory, org);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, org);
        var token = await McpTestData.IssueAsync(owner, Permissions.Roles.Read);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IFeatureDefinitionContributor, TestAreaCapabilitySource>();
            services.AddScoped<IReadCapabilitySource, TestAreaCapabilitySource>();
        }));
        using var mcp = McpTestData.Client(host);
        var tools = await McpTestData.ToolsAsync(mcp, token);
        var unknown = (await McpTestData.CallAsync(mcp, token, "unknown_v1", new { })).GetProperty("error");
        foreach (var key in new[] { "my_organizations_v1", "my_test_widgets_v1" })
        {
            Assert.DoesNotContain(key, tools);
            var error = (await McpTestData.CallAsync(mcp, token, key, new { })).GetProperty("error");
            Assert.Equal(unknown.GetProperty("code").GetInt32(), error.GetProperty("code").GetInt32());
            Assert.Equal(unknown.GetProperty("message").GetString(), error.GetProperty("message").GetString());
        }

        await AssistantTestData.PersonalAsync(factory, true);
        try
        {
            using var app = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(account.UserId, Access.Consumer)))));
            using var scope = app.Services.CreateScope();
            var provider = scope.ServiceProvider;
            provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(personal, TenantKind.Personal);
            await AssistantExecutionActorTests.AcceptNoticeAsync(provider);
            var mine = await provider.GetRequiredService<AssistantToolCatalog>().ListAsync(Ct);
            Assert.DoesNotContain(mine, item => item.Key == TestAreaCapabilitySource.ReadKey);
            var organizations = await Assert.Single(mine, item => item.Key == "my_organizations").ExecuteAsync(Args(new { }), Ct);
            Assert.True(organizations.IsSuccess, organizations.Error.Code);
            var widgets = await Assert.Single(mine, item => item.Key == "my_test_widgets").ExecuteAsync(Args(new { }), Ct);
            Assert.True(widgets.IsSuccess, widgets.Error.Code);
            var data = Assert.IsType<AssistantCapabilityProjectionToolData>(widgets.Value);
            Assert.Contains("W-01", JsonSerializer.Serialize(data.Data), StringComparison.Ordinal);
        }
        finally
        {
            await AssistantTestData.PersonalAsync(factory, false);
        }
    }
}

using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// IA-04 (parte MCP): una lectura inventada registrada solo por <see cref="IReadCapabilitySource"/> aparece en MCP con su
/// descripción del área sin tocar el servidor MCP, y desaparece al apagar su módulo.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpCustomAreaCapabilityTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task IA04_custom_area_source_appears_in_mcp_with_area_texts_and_disappears_when_module_is_off()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IFeatureDefinitionContributor, TestAreaCapabilitySource>();
            services.AddScoped<IReadCapabilitySource, TestAreaCapabilitySource>();
        }));
        using var owner = McpTestData.Client(host);
        var person = await AccountJourney.RegisterAsync(host, owner, Ct);
        var orgId = await OrganizationJourney.StageAsync(host, person, "IA04 MCP", Ct);
        await McpTestData.EnableAsync(factory, orgId);
        await TestAreaCapabilitySource.SetModuleAsync(factory.Services, orgId, enabled: true, Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, orgId);
        var token = await McpTestData.IssueAsync(owner, Permissions.Roles.Read);
        using var mcp = McpTestData.Client(host);

        var listedOn = await McpTestData.RpcAsync(mcp, token, "tools/list", new { });
        var widgetTool = listedOn.GetProperty("result").GetProperty("tools").EnumerateArray()
            .SingleOrDefault(tool => tool.GetProperty("name").GetString() == TestAreaCapabilitySource.McpToolName);
        Assert.Equal(JsonValueKind.Object, widgetTool.ValueKind);
        Assert.Equal("Lista los widgets del área de prueba.", widgetTool.GetProperty("description").GetString());

        var called = await McpTestData.ReadAsync(mcp, token, TestAreaCapabilitySource.McpToolName, new { });
        Assert.Equal(1, called.GetProperty("value").GetProperty("totalCount").GetInt32());

        await TestAreaCapabilitySource.SetModuleAsync(factory.Services, orgId, enabled: false, Ct);
        var toolsOff = await McpTestData.ToolsAsync(mcp, token);
        Assert.DoesNotContain(TestAreaCapabilitySource.McpToolName, toolsOff);
        Assert.True((await McpTestData.CallAsync(mcp, token, TestAreaCapabilitySource.McpToolName, new { })).TryGetProperty("error", out _));
    }
}

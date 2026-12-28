using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Expone al control de cobertura las rutas y declaraciones reales de cada acceso, con la misma normalización.</summary>
public sealed partial class CapabilityDeclarationTests
{
    [Fact]
    public void Every_mcp_action_with_a_target_has_a_published_read_of_the_same_route()
    {
        var writers = CapabilityCoverageTests.McpWriters();
        var actions = DeclaredActions().Where(action => action.Target is not null && writers.Contains(action.SaveRoute)
            && action.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)).ToArray();
        var reads = DeclaredReads();
        Assert.NotEmpty(actions);
        Assert.All(actions, action => Assert.True(HasMcpRead(action.Target!.ReadRoute, reads),
            $"{action.Id}@{action.Version} necesita una lectura MCP de {action.Target.ReadRoute}"));
    }

    [Fact]
    public void The_target_read_must_match_the_route_access_and_channel()
    {
        const string route = "GET api/organization/example/{id}";
        var read = new ReadCapability("org_example", 1, Access.Business, [], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = [route],
            Screen = null,
        };
        Assert.True(HasMcpRead(route, [read]));
        Assert.False(HasMcpRead(route, []));
        Assert.False(HasMcpRead(route, [read with { Routes = ["GET api/organization/example"] }]));
        Assert.False(HasMcpRead(route, [read with { Access = Access.Platform }]));
        Assert.False(HasMcpRead(route, [read with { Exposure = read.Exposure.Without(CapabilityChannel.Mcp, "Solo en pantalla.") }]));
    }

    private static bool HasMcpRead(string route, IEnumerable<ReadCapability> reads) =>
        reads.Any(read => read.Access is null or Access.Business
            && read.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)
            && read.Routes.Contains(route, StringComparer.OrdinalIgnoreCase));

    internal static IEnumerable<string> HttpRoutesFor(Access access) => ApiRoutes.Value
        .Where(route => route.Verb is "GET" or "POST" or "PUT" or "PATCH" or "DELETE"
            && (route.Method.GetCustomAttribute<AccessAttribute>(inherit: true)
                ?? route.Controller.GetCustomAttribute<AccessAttribute>(inherit: true))?.Allowed.Contains(access) == true)
        .Select(route => $"{route.Verb} {route.Template}");

    internal static IEnumerable<string> DeclaredRoutesFor(Access access)
    {
        var reads = DeclaredReads().Where(read => read.Access is null || read.Access == access).SelectMany(read => read.Routes);
        var reports = DeclaredDatasets().Where(dataset => dataset.Access == access).SelectMany(dataset => dataset.Routes);
        var writes = DeclaredActions().Where(action => action.Requirement.Kind switch
        {
            AssistantActionRequirementKind.Platform => access == Access.Platform,
            AssistantActionRequirementKind.Consumer => access == Access.Consumer,
            _ => access == Access.Business,
        }).Select(action => action.SaveRoute);
        return reads.Concat(reports).Concat(writes);
    }
}

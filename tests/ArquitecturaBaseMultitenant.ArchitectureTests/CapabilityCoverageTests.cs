using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Tenancy;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>ADR 0074: toda escritura Business sale por una acción con adaptador o tiene una excepción explícita.</summary>
public sealed class CapabilityCoverageTests
{
    private static readonly StringComparer Routes = StringComparer.OrdinalIgnoreCase;

    [Fact]
    public void Every_business_write_has_a_mcp_writer_or_a_specific_reason_on_the_closed_list()
    {
        var business = AssistantActionDeclarationTests.BusinessWrites().ToHashSet(Routes);
        var actions = AssistantActionDeclarationTests.BusinessActionRoutes().ToHashSet(Routes);
        var covered = McpWriters();
        var exemptions = Exemptions();

        Assert.NotEmpty(covered);
        Assert.True(exemptions.Count <= 105, "The MCP exception list may only shrink.");
        Assert.All(covered, route =>
        {
            Assert.Contains(route, business);
            Assert.Contains(route, actions);
        });
        Assert.All(exemptions, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value)));
        Assert.Empty(exemptions.Keys.Intersect(covered, Routes));
        Assert.Empty(exemptions.Keys.Except(business, Routes));
        var gaps = business.Except(covered, Routes).Except(exemptions.Keys, Routes)
            .Except(ClosedStageNo501ContractTests.TemporaryPlaceholdersWithoutLeadingSlash(), Routes)
            .Order(Routes).ToArray();
        Assert.True(gaps.Length == 0, string.Join(Environment.NewLine, gaps));
    }

    internal static HashSet<string> McpWriters()
    {
        var api = typeof(AccessAttribute).Assembly;
        var writer = api.GetType("ArquitecturaBaseMultitenant.Api.Mcp.IMcpActionWriter", throwOnError: true)!;
        var routes = writer.GetProperty("SaveRoutes")!;
        return api.GetTypes().Where(type => !type.IsAbstract && writer.IsAssignableFrom(type))
            .SelectMany(type =>
            {
                var ctor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single();
                var value = ctor.Invoke(new object?[ctor.GetParameters().Length]);
                return (IReadOnlyList<string>)routes.GetValue(value)!;
            }).ToHashSet(Routes);
    }

    // Las pendientes se eliminan cuando entra el writer de la acción. Las exclusiones tienen un motivo de canal.
    private static Dictionary<string, string> Exemptions() =>
        File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests", "McpWriteCoverage.tsv"))
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('\t', 2))
            .ToDictionary(parts => parts[0], parts => parts[1], Routes);
}

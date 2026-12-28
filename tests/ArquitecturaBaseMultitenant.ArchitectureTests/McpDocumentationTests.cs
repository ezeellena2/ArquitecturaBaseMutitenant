using System.Globalization;
using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Las fichas funcionales documentan las capacidades Business que puede descubrir una credencial por MCP.</summary>
public sealed class McpDocumentationTests
{
    [Fact]
    public void Every_mcp_tool_has_a_documented_call_and_response()
    {
        var featuresDir = Path.Combine(SolutionRoot.FullPath, "docs", "features");
        var docs = Directory.EnumerateFiles(featuresDir, "*.md", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(File.ReadAllText)
            .ToArray();
        var reads = CreateSources<IReadCapabilitySource>(typeof(IReadCapabilitySource).Assembly)
            .SelectMany(source => source.Capabilities)
            .Where(read => read.Access is null or Access.Business && read.Exposure.Allows(CapabilityChannel.Mcp, Access.Business))
            .Select(read => Name(read.Key, read.Version)).ToHashSet(StringComparer.Ordinal);
        var reports = CreateSources<IReportDatasetSource>(typeof(ApplicationDbContext).Assembly)
            .SelectMany(source => source.Datasets)
            .Where(report => report.Access == Access.Business && report.Exposure.Allows(CapabilityChannel.Mcp, Access.Business))
            .Select(report => Name(report.Key, report.Version));
        var writers = CapabilityCoverageTests.McpWriters();
        var writes = AssistantActionDeclarationTests.DeclaredBusinessMcpActions()
            .Where(action => action.Exposure.Allows(CapabilityChannel.Mcp, Access.Business) && writers.Contains(action.SaveRoute))
            .ToDictionary(action => Name(action.Id, action.Version), StringComparer.Ordinal);
        var tools = reads.Concat(reports).Concat(writes.Keys).Append("submit_feedback_v1").Append("org_help_v1").ToArray();
        Assert.Equal(tools.Length, tools.Distinct(StringComparer.Ordinal).Count());

        foreach (var tool in tools)
        {
            var heading = "### `" + tool + "`";
            var section = FindSection(docs, heading);
            Assert.True(section is not null, $"Missing section for {tool} in docs/features/*.md.");
            var call = Example(section!, "Llamada");
            using var arguments = JsonDocument.Parse(call);
            Assert.Equal(tool, arguments.RootElement.GetProperty("name").GetString());
            Assert.Equal(JsonValueKind.Object, arguments.RootElement.GetProperty("arguments").ValueKind);
            // Un ejemplo que se copia tiene que andar: el servidor rechaza un dato de más, como la versión donde no va.
            if (writes.TryGetValue(tool, out var action))
                Assert.True(McpActionArguments.Parse(action, arguments.RootElement.GetProperty("arguments")).IsSuccess, $"The server rejects the documented call of {tool}.");
            using var response = JsonDocument.Parse(Example(section!, "Respuesta"));
            Assert.Equal(JsonValueKind.Object, response.RootElement.ValueKind);
            // Una lectura entrega su dato adentro de «value»: un ejemplo sin eso manda a leer campos que no llegan.
            if (reads.Contains(tool))
                Assert.True(response.RootElement.TryGetProperty("value", out _), $"The response of {tool} must show its data inside value.");
        }
    }

    private static string? FindSection(string[] docs, string heading)
    {
        foreach (var doc in docs)
        {
            var start = doc.IndexOf(heading, StringComparison.Ordinal);
            if (start < 0) continue;
            var end = doc.IndexOf("\n##", start, StringComparison.Ordinal);
            return end < 0 ? doc[start..] : doc[start..end];
        }
        return null;
    }

    private static string Example(string section, string label)
    {
        var prefix = label + " `";
        var start = section.IndexOf(prefix, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Missing {label} in {section}.");
        start += prefix.Length;
        return section[start..section.IndexOf('`', start)];
    }

    private static IEnumerable<T> CreateSources<T>(Assembly assembly) =>
        assembly.GetTypes().Where(type => !type.IsAbstract && typeof(T).IsAssignableFrom(type)).Select(type =>
        {
            var ctor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single();
            return (T)ctor.Invoke(new object?[ctor.GetParameters().Length]);
        });

    private static string Name(string key, int version) =>
        key.Replace('.', '_') + "_v" + version.ToString(CultureInfo.InvariantCulture);
}

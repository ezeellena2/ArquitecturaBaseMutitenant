using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Integrations;
using ArquitecturaBaseMultitenant.Domain.Users;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Proyecta el catálogo vivo a los nombres y esquemas del protocolo MCP.</summary>
internal sealed class McpCapabilityCatalog(IEnumerable<IReadCapabilitySource> reads, ReportQueryPolicy reports,
    IntegrationCapabilityCaller caller, ICapabilityReadOnlyScope readOnly)
{
    public async Task<IReadOnlyList<McpCapability>> ListAsync(CancellationToken ct)
    {
        var list = new List<McpCapability>();
        foreach (var read in reads.SelectMany(source => source.Capabilities).Where(read => read.Access == Access.Business))
        {
            var authorizer = read.Parameters.Any(parameter => parameter is { Name: "companyId", Required: true })
                ? caller.ForRequiredCompany() : caller;
            var invoker = new CapabilityInvoker(authorizer, readOnly);
            if (await invoker.IsAvailableAsync(read, ct))
                list.Add(new McpCapability(new Tool
                {
                    Name = Name(read.Key, read.Version),
                    Description = McpTexts.Get("Read." + read.Key),
                    InputSchema = CapabilitySchema.Of(read.Parameters),
                }, invoker, Read: read));
        }

        foreach (var report in reports.All.Where(dataset => dataset.Access == Access.Business))
        {
            var invoker = new CapabilityInvoker(caller, readOnly);
            if (await invoker.IsAvailableAsync(report.ToCapability(), ct))
                list.Add(new McpCapability(new Tool
                {
                    Name = Name(report.Key, report.Version),
                    Description = ReportTexts.Name(report, CultureInfo.CurrentUICulture),
                    InputSchema = McpSchemas.Report(report),
                }, invoker, Report: report));
        }

        return list.OrderBy(entry => entry.Tool.Name, StringComparer.Ordinal).ToArray();
    }

    internal static string Name(string key, int version) => string.Concat(key.Replace('.', '_'), "_v",
        version.ToString(CultureInfo.InvariantCulture));
}

internal sealed record McpCapability(Tool Tool, CapabilityInvoker Invoker, ReadCapability? Read = null,
    ReportDatasetDefinition? Report = null);

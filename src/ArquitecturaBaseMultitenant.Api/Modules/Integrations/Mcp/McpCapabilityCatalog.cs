using System.Globalization;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Proyecta el catálogo vivo a los nombres y esquemas del protocolo MCP.</summary>
internal sealed class McpCapabilityCatalog(IEnumerable<IReadCapabilitySource> reads, ReportQueryPolicy reports,
    IntegrationCapabilityCaller caller, ICapabilityReadOnlyScope readOnly, IEnumerable<IAssistantActionSource> actions,
    IEnumerable<IMcpActionWriter> writers)
{
    public async Task<IReadOnlyList<McpCapability>> ListAsync(CancellationToken ct, string? toolName = null)
    {
        var list = new List<McpCapability>();
        foreach (var read in reads.SelectMany(source => source.Capabilities).Where(read => read.Access == Access.Business))
        {
            var name = Name(read.Key, read.Version);
            if (toolName is not null && toolName != name) continue;
            var authorizer = read.Parameters.Any(parameter => parameter is { Name: "companyId", Required: true })
                ? caller.ForRequiredCompany() : caller;
            var invoker = new CapabilityInvoker(authorizer, readOnly);
            if (await invoker.IsAvailableAsync(read, ct))
                list.Add(new McpCapability(new Tool
                {
                    Name = name,
                    Description = McpTexts.Get("Read." + read.Key),
                    InputSchema = CapabilitySchema.Of(read.Parameters),
                }, invoker, Read: read));
        }

        foreach (var report in reports.All.Where(dataset => dataset.Access == Access.Business))
        {
            var name = Name(report.Key, report.Version);
            if (toolName is not null && toolName != name) continue;
            var invoker = new CapabilityInvoker(caller, readOnly);
            if (await invoker.IsAvailableAsync(report.ToCapability(), ct))
                list.Add(new McpCapability(new Tool
                {
                    Name = name,
                    Description = ReportTexts.Name(report, CultureInfo.CurrentUICulture),
                    InputSchema = McpSchemas.Report(report),
                }, invoker, Report: report));
        }

        foreach (var source in actions.OfType<IAssistantActionSaveSource>())
            foreach (var action in source.Definitions)
            {
                var name = Name(action.Id, action.Version);
                if (toolName is not null && toolName != name) continue;
                if (!writers.Any(writer => writer.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal))
                    || !await CanDiscoverAsync(action, ct)) continue;
                list.Add(new McpCapability(new Tool
                {
                    Name = name,
                    Description = source.Texts.GetString(ActionTexts.DescriptionKey(action), CultureInfo.CurrentUICulture),
                    InputSchema = McpActionSchema.Of(action, source.Texts),
                }, Action: new McpAction(source, action)));
            }

        if ((toolName is null or McpFeedbackTool.Name)
            && await caller.CanInvokeAsync(Access.Business, [], null, null, ct))
            list.Add(new McpCapability(McpFeedbackTool.Describe()));

        return list.OrderBy(entry => entry.Tool.Name, StringComparer.Ordinal).ToArray();
    }

    private async Task<bool> CanDiscoverAsync(AssistantActionDefinition action, CancellationToken ct)
    {
        var requirement = action.Requirement;
        if (requirement.Permission is not { } permission) return false;
        if (requirement.Kind == AssistantActionRequirementKind.Organization)
            return await caller.CanInvokeAsync(Access.Business, [permission], action.Module, null, ct);
        if (requirement.Kind != AssistantActionRequirementKind.Company) return false;
        return await caller.ForRequiredCompany().CanInvokeAsync(Access.Business, [permission], action.Module, null, ct)
            || (requirement.OrganizationPermission is { } organization
                && await caller.CanInvokeAsync(Access.Business, [organization], action.Module, null, ct));
    }

    internal static string Name(string key, int version) => string.Concat(key.Replace('.', '_'), "_v",
        version.ToString(CultureInfo.InvariantCulture));
}

internal sealed record McpCapability(Tool Tool, CapabilityInvoker? Invoker = null, ReadCapability? Read = null,
    ReportDatasetDefinition? Report = null, McpAction? Action = null);

internal sealed record McpAction(IAssistantActionSaveSource Source, AssistantActionDefinition Definition);

using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Proyecta el catálogo vivo a los nombres y esquemas del protocolo MCP.</summary>
internal sealed class McpCapabilityCatalog(IEnumerable<IReadCapabilitySource> reads, ReportQueryPolicy reports,
    IntegrationCapabilityCaller caller, ICapabilityReadOnlyScope readOnly, IEnumerable<IAssistantActionSource> actions,
    IEnumerable<IMcpActionWriter> writers, IHelpArticleReader help)
{
    public async Task<IReadOnlyList<McpCapability>> ListAsync(CancellationToken ct, string? toolName = null)
    {
        var discovery = toolName is null ? await caller.ForDiscoveryAsync(ct) : null;
        if (toolName is null && discovery is null) return [];

        var liveCompany = caller.ForRequiredCompany();
        var organization = discovery?.Organization ?? caller;
        var company = discovery?.RequiredCompany ?? liveCompany;
        var liveInvoker = new CapabilityInvoker(caller, readOnly);
        var liveCompanyInvoker = new CapabilityInvoker(liveCompany, readOnly);
        var available = discovery is null ? liveInvoker : new CapabilityInvoker(organization, readOnly);
        var availableForCompany = discovery is null ? liveCompanyInvoker : new CapabilityInvoker(company, readOnly);

        var list = new List<McpCapability>();
        await AddReadsAsync(list, toolName, available, availableForCompany, liveInvoker, liveCompanyInvoker, ct);
        await AddReportsAsync(list, toolName, available, availableForCompany, liveInvoker, liveCompanyInvoker, ct);
        await AddActionsAsync(list, toolName, organization, company, ct);
        await AddBuiltInToolsAsync(list, toolName, organization, ct);

        return list.OrderBy(entry => entry.Tool.Name, StringComparer.Ordinal).ToArray();
    }

    private async Task AddReadsAsync(List<McpCapability> list, string? toolName, CapabilityInvoker available,
        CapabilityInvoker availableForCompany, CapabilityInvoker liveInvoker, CapabilityInvoker liveCompanyInvoker, CancellationToken ct)
    {
        var culture = CultureInfo.CurrentUICulture;
        foreach (var (source, read) in reads.SelectMany(source => source.Capabilities.Select(read => (source, read)))
            .Where(pair => pair.read.Access is null or Access.Business && pair.read.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)))
        {
            var name = Name(read.Key, read.Version);
            if (toolName is not null && toolName != name) continue;
            var needsCompany = read.Parameters.Any(parameter => parameter is { Name: "companyId", Required: true });
            var availability = needsCompany ? availableForCompany : available;
            if (await availability.IsAvailableAsync(read, ct))
                list.Add(new McpCapability(new Tool
                {
                    Name = name,
                    Description = CapabilityTexts.ReadDescription(source, read, culture),
                    InputSchema = CapabilitySchema.ForRead(read, source.Texts, culture),
                }, needsCompany ? liveCompanyInvoker : liveInvoker, Read: read));
        }
    }

    private async Task AddReportsAsync(List<McpCapability> list, string? toolName, CapabilityInvoker available,
        CapabilityInvoker availableForCompany, CapabilityInvoker liveInvoker, CapabilityInvoker liveCompanyInvoker, CancellationToken ct)
    {
        foreach (var report in reports.All
            .Where(dataset => dataset.Access == Access.Business && dataset.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)))
        {
            var name = Name(report.Key, report.Version);
            if (toolName is not null && toolName != name) continue;
            var needsCompany = report.Permissions.Any(Permissions.CompanyScoped.Contains);
            var availability = needsCompany ? availableForCompany : available;
            if (await availability.IsAvailableAsync(report.ToCapability(), ct))
                list.Add(new McpCapability(new Tool
                {
                    Name = name,
                    Description = ReportDescription(report),
                    InputSchema = McpSchemas.Report(report),
                }, needsCompany ? liveCompanyInvoker : liveInvoker, Report: report));
        }
    }

    private async Task AddActionsAsync(List<McpCapability> list, string? toolName, ICapabilityCaller organization,
        ICapabilityCaller company, CancellationToken ct)
    {
        foreach (var source in actions.OfType<IAssistantActionSaveSource>())
            foreach (var action in source.Definitions)
            {
                var name = Name(action.Id, action.Version);
                if (toolName is not null && toolName != name) continue;
                if (!action.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)
                    || !writers.Any(writer => writer.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal))
                    || !await CanDiscoverAsync(action, organization, company, ct)) continue;
                list.Add(new McpCapability(new Tool
                {
                    Name = name,
                    Description = source.Texts.GetString(ActionTexts.DescriptionKey(action), CultureInfo.CurrentUICulture),
                    InputSchema = McpActionSchema.Of(action, source.Texts),
                }, Action: new McpAction(source, action)));
            }
    }

    private async Task AddBuiltInToolsAsync(List<McpCapability> list, string? toolName,
        ICapabilityCaller organization, CancellationToken ct)
    {
        if (toolName is not (null or McpFeedbackTool.Name or McpHelpTool.Name)
            || !await organization.CanInvokeAsync(Access.Business, [], null, null, ct)) return;
        if (toolName is null or McpFeedbackTool.Name) list.Add(new McpCapability(McpFeedbackTool.Describe()));
        // Los artículos vienen con un módulo que puede no estar instalado: sin ninguno para la organización, no hay qué consultar.
        if (toolName is null or McpHelpTool.Name && help.Catalog.Any(article =>
            article.Accesses.Contains(Access.Business) && article.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)))
            list.Add(new McpCapability(McpHelpTool.Describe()));
    }

    private static string ReportDescription(ReportDatasetDefinition report)
    {
        var culture = CultureInfo.CurrentUICulture;
        var name = ReportTexts.Name(report, culture);
        return ReportTexts.DynamicFields(report, culture) is { } fields ? $"{name}. {fields}" : name;
    }

    private static async Task<bool> CanDiscoverAsync(AssistantActionDefinition action, ICapabilityCaller organization,
        ICapabilityCaller company, CancellationToken ct)
    {
        var requirement = action.Requirement;
        if (requirement.Permission is not { } permission || !await AlsoRequiredModulesOnAsync(organization, action, ct)) return false;
        if (requirement.Kind == AssistantActionRequirementKind.Organization)
            return await organization.CanInvokeAsync(Access.Business, [permission], action.Module, null, ct);
        if (requirement.Kind != AssistantActionRequirementKind.Company) return false;
        return await company.CanInvokeAsync(Access.Business, [permission], action.Module, null, ct)
            || (requirement.OrganizationPermission is { } organizationPermission
                && await organization.CanInvokeAsync(Access.Business, [organizationPermission], action.Module, null, ct));
    }

    /// <summary>
    /// Los otros módulos que pide la ruta que guarda, como la compuerta de su <c>[FeatureGate]</c>: <see
    /// cref="ICapabilityCaller.CanInvokeAsync"/> mira uno solo, el de <see cref="AssistantActionDefinition.Module"/>.
    /// </summary>
    internal static async Task<bool> AlsoRequiredModulesOnAsync(ICapabilityCaller caller, AssistantActionDefinition action,
        CancellationToken ct)
    {
        foreach (var module in action.AlsoRequires)
            if (!await caller.CanInvokeAsync(Access.Business, [], module, null, ct)) return false;
        return true;
    }

    internal static string Name(string key, int version) => string.Concat(key.Replace('.', '_'), "_v",
        VersionWireFormatter.Format(version));
}

internal sealed record McpCapability(Tool Tool, CapabilityInvoker? Invoker = null, ReadCapability? Read = null,
    ReportDatasetDefinition? Report = null, McpAction? Action = null);

internal sealed record McpAction(IAssistantActionSaveSource Source, AssistantActionDefinition Definition);

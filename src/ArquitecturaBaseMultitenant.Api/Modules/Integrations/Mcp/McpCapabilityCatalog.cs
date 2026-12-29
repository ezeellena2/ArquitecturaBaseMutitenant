using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Proyecta el catálogo vivo a los nombres y esquemas del protocolo MCP.</summary>
internal sealed class McpCapabilityCatalog(IEnumerable<IReadCapabilitySource> reads, ReportQueryPolicy reports,
    IntegrationCapabilityCaller caller, ICapabilityReadOnlyScope readOnly, IEnumerable<IAssistantActionSource> actions,
    IEnumerable<IMcpActionWriter> writers, IHelpArticleReader help, ICompanyReader? companies = null) : IIntegrationToolCatalog
{
    private IEnumerable<(IReadCapabilitySource Source, ReadCapability Read)> PublishedReads =>
        reads.SelectMany(source => source.Capabilities.Select(read => (source, read)))
            .Where(pair => pair.read.Access is null or Access.Business && pair.read.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));

    private IEnumerable<ReportDatasetDefinition> PublishedReports => reports.All
        .Where(dataset => dataset.Access == Access.Business && dataset.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));

    private IEnumerable<McpAction> PublishedActions => actions.OfType<IAssistantActionSaveSource>()
        .SelectMany(source => source.Definitions.Select(action => new McpAction(source, action)))
        .Where(entry => entry.Definition.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)
            && writers.Any(writer => writer.SaveRoutes.Contains(entry.Definition.SaveRoute, StringComparer.Ordinal)));

    private bool HasHelp => help.Catalog.Any(article => article.ForIntegrations && article.Exposure.Allows(CapabilityChannel.Mcp, Access.Business) && article.Accesses.Contains(Access.Business));

    public async Task<IReadOnlyList<IntegrationToolResponse>> DescribeAsync(IntegrationCapabilityCaller.Discovery? discovery,
        bool selected, CancellationToken cancellationToken)
    {
        var visible = discovery is null ? new HashSet<string>(StringComparer.Ordinal)
            : (await ProjectAsync(discovery, null, cancellationToken)).Select(entry => entry.Tool.Name).ToHashSet(StringComparer.Ordinal);
        var result = new List<IntegrationToolResponse>();
        var culture = CultureInfo.CurrentUICulture;
        void Add(string name, string title, string description, bool saves, string? permission, string example,
            bool external = false) =>
            result.Add(new(name, title, description, saves, permission, example, selected ? visible.Contains(name) : null, external));

        foreach (var (source, read) in PublishedReads)
            Add(Name(read.Key, read.Version), CapabilityTexts.ReadSubject(source, read, culture),
                CapabilityTexts.ReadDescription(source, read, culture), false, Required(read.Permissions, read.AnyOfPermissions),
                CapabilityTexts.ReadExample(source, read, culture), read.ExternalText.Count > 0);
        foreach (var report in PublishedReports)
            Add(Name(report.Key, report.Version), ReportTexts.Name(report, culture), ReportDescription(report), false,
                Required(report.Permissions), ReportTexts.Example(report, culture) ?? ReportTexts.Name(report, culture));
        foreach (var (source, action) in PublishedActions)
        {
            string Text(string key) => source.Texts.GetString(key, culture) ?? action.Id;
            Add(Name(action.Id, action.Version), Text(ActionTexts.NameKey(action)), Text(ActionTexts.DescriptionKey(action)),
                true, Required([], [.. new[] { action.Requirement.Permission, action.Requirement.OrganizationPermission }.OfType<string>()]),
                Text(ActionTexts.ExampleKey(action)));
        }
        Add(McpFeedbackTool.Name, McpTexts.Get("FeedbackTitle"), McpTexts.Get("Feedback"), true, null, McpTexts.Get("FeedbackExample"));
        if (HasHelp) Add(McpHelpTool.Name, McpTexts.Get("HelpTitle"), McpTexts.Get("Help"), false, null, McpTexts.Get("HelpExample"));
        return result.OrderBy(entry => entry.Name, StringComparer.Ordinal).ToArray();

        static string? Required(IReadOnlyList<string> permissions, IReadOnlyList<string>? alternatives = null)
        {
            var labels = permissions.Select(PermissionTexts.Permission).ToList();
            if (alternatives is { Count: > 0 })
                labels.Add(string.Join(" / ", alternatives.Select(PermissionTexts.Permission)));
            return labels.Count == 0 ? null : string.Join(" + ", labels);
        }
    }

    public async Task<IReadOnlyList<McpCapability>> ListAsync(CancellationToken ct, string? toolName = null)
    {
        var discovery = toolName is null ? await caller.ForDiscoveryAsync(ct) : null;
        if (toolName is null && discovery is null) return [];
        return await ProjectAsync(discovery, toolName, ct);
    }

    private async Task<IReadOnlyList<McpCapability>> ProjectAsync(IntegrationCapabilityCaller.Discovery? discovery,
        string? toolName, CancellationToken ct)
    {
        var liveCompany = caller.ForRequiredCompany();
        var organization = discovery?.Organization ?? caller;
        var company = discovery?.RequiredCompany ?? liveCompany;
        var liveInvoker = new CapabilityInvoker(caller, readOnly);
        var liveCompanyInvoker = new CapabilityInvoker(liveCompany, readOnly, companies);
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
        foreach (var (source, read) in PublishedReads)
        {
            var name = Name(read.Key, read.Version);
            if (toolName is not null && toolName != name) continue;
            var needsCompany = read.Parameters.Any(parameter => parameter is { Name: "companyId", Required: true });
            var availability = needsCompany ? availableForCompany : available;
            if (await availability.IsAvailableAsync(read, ct))
                list.Add(new McpCapability(new Tool
                {
                    Name = name,
                    Annotations = new ToolAnnotations { ReadOnlyHint = true, DestructiveHint = false },
                    Description = read.ExternalText.Count == 0 ? CapabilityTexts.ReadDescription(source, read, culture)
                        : $"{CapabilityTexts.ReadDescription(source, read, culture)} {McpTexts.Get("ExternalText")}",
                    Meta = read.ExternalText.Count == 0 ? null
                        : new JsonObject { ["externalText"] = JsonSerializer.SerializeToNode(read.ExternalText) },
                    InputSchema = CapabilitySchema.ForRead(read, source.Texts, culture),
                }, needsCompany ? liveCompanyInvoker : liveInvoker, Read: read));
        }
    }

    private async Task AddReportsAsync(List<McpCapability> list, string? toolName, CapabilityInvoker available,
        CapabilityInvoker availableForCompany, CapabilityInvoker liveInvoker, CapabilityInvoker liveCompanyInvoker, CancellationToken ct)
    {
        foreach (var report in PublishedReports)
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
                    Annotations = new ToolAnnotations { ReadOnlyHint = true, DestructiveHint = false },
                    InputSchema = McpSchemas.Report(report),
                }, needsCompany ? liveCompanyInvoker : liveInvoker, Report: report));
        }
    }

    private async Task AddActionsAsync(List<McpCapability> list, string? toolName, ICapabilityCaller organization,
        ICapabilityCaller company, CancellationToken ct)
    {
        foreach (var (source, action) in PublishedActions)
        {
            var name = Name(action.Id, action.Version);
            if (toolName is not null && toolName != name) continue;
            if (!await CanDiscoverAsync(action, organization, company, ct)) continue;
            list.Add(new McpCapability(new Tool
            {
                Name = name,
                Description = source.Texts.GetString(ActionTexts.DescriptionKey(action), CultureInfo.CurrentUICulture),
                Annotations = new ToolAnnotations
                {
                    ReadOnlyHint = false,
                    DestructiveHint = action.Kind == AssistantActionKind.Remove
                        || action.Confirmation == AssistantActionConfirmation.RemoveConfirmation
                        || action.SaveRoute.StartsWith("DELETE ", StringComparison.Ordinal),
                },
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
        if (toolName is null or McpHelpTool.Name && HasHelp)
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

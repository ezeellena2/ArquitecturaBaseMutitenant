using System.Collections.ObjectModel;
using System.Globalization;
using System.Resources;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Proyecta las mismas fuentes del turno por acceso, sin llamar al proveedor ni ejecutar las operaciones.</summary>
internal sealed class AssistantCapabilityCatalogBuilder(IEnumerable<IReadCapabilitySource> reads, ReportQueryPolicy reports,
    IEnumerable<IAssistantActionSource> actions, IHelpArticleReader help, AssistantHelpAvailabilityPolicy availability,
    AssistantActionQualifications qualifications, IAssistantSettingsReader settings, IAssistantModelReader models, ModuleTexts modules)
{
    internal async Task<AssistantCapabilitiesResponse> BuildAsync(IReadOnlyList<Access> accesses, bool all, bool global,
        IReadOnlyList<string> held, BusinessPermissions? business, CancellationToken ct)
    {
        var requirements = new List<AssistantReadRequirement>();
        var explanations = new List<AssistantCatalogExplanation>();
        var areas = new List<AssistantCapabilityArea>();
        foreach (var access in accesses)
        {
            var entries = Entries(access).ToArray();
            var enabled = new HashSet<string>(StringComparer.Ordinal);
            if (!global)
            {
                foreach (var module in entries.SelectMany(row => row.Modules).Append("integrations").Distinct(StringComparer.Ordinal))
                    if (await availability.IsAvailableAsync(module, ct)) enabled.Add(module);
                if (access != Access.Consumer)
                {
                    var gate = access == Access.Business ? Permissions.Assistant.Use : PlatformPermissions.Assistant.Use;
                    requirements.Add(new([gate], [], null, ReadOnlySet<Guid>.Empty));
                    if (all) requirements.Add(new([access == Access.Business ? Permissions.Assistant.Configure : PlatformPermissions.Assistant.Read],
                        [], null, ReadOnlySet<Guid>.Empty));
                }
            }

            var model = global || qualifications.Rows.Count == 0 ? null : await ActiveModelAsync(access, ct);
            var available = new List<(string Area, AssistantCapabilityItem Item)>();
            foreach (var entry in entries)
            {
                var disabled = global ? null : entry.Modules.FirstOrDefault(module => !enabled.Contains(module));
                var off = disabled is not null;
                var app = off ? Text("ModuleOff") : entry.Exposure.ExclusionReason(CapabilityChannel.Assistant, access);
                if (app is null && entry.Action is { } action
                    && !(global ? qualifications.IsOffered(action) : model is not null && qualifications.IsQualified(action, model)))
                    app = Text(access == Access.Platform || global ? "Unqualified" : "NotYet");
                if (!all && (!Allows(entry, held, business) || app is not null))
                {
                    var reason = Explain(entry, access, disabled, held, business);
                    explanations.Add(new(entry.Example, entry.Description, reason));
                    continue;
                }

                var mcp = access != Access.Business || !entry.Mcp ? Text("OnlyApp")
                    : entry.Exposure.ExclusionReason(CapabilityChannel.Mcp, access)
                        ?? (off || !global && !enabled.Contains("integrations") ? Text("ModuleOff") : null);
                var item = new AssistantCapabilityItem(entry.Kind, entry.Key, entry.Version, entry.Example, entry.Description,
                    entry.Action?.ConfirmIn switch
                    {
                        AssistantActionConfirmIn.Chat => "chat",
                        AssistantActionConfirmIn.Screen => "screen",
                        _ => null,
                    }, PermissionLabel(entry),
                    [new("assistant", app is null, app), new("mcp", mcp is null, mcp)]);
                available.Add((entry.Area, item));
                if (!all)
                {
                    if (entry.Required.Count > 0 || entry.AnyOf.Count > 0)
                        requirements.Add(new(entry.Required, entry.AnyOf, null, ReadOnlySet<Guid>.Empty));
                    foreach (var module in entry.Modules)
                        requirements.Add(new([], [], module, ReadOnlySet<Guid>.Empty));
                }
            }

            var name = access.ToString().ToLowerInvariant();
            foreach (var area in available.GroupBy(pair => pair.Area).OrderBy(group => group.Key, StringComparer.CurrentCulture))
                areas.Add(new(name, area.Key, area.Select(pair => pair.Item).OrderBy(item => item.Example, StringComparer.CurrentCulture).ToArray()));
        }
        return new(areas) { Requirements = requirements, Explanations = explanations };
    }

    private string Explain(Entry entry, Access access, string? disabled, IReadOnlyList<string> held, BusinessPermissions? business)
    {
        var culture = CultureInfo.CurrentUICulture;
        if (disabled is not null && access == Access.Business)
            return string.Format(culture, CompositeFormat.Parse(Text("DisabledModule")), modules.Name(disabled, culture),
                PermissionTexts.Permission(Permissions.Modules.Manage));
        if (!Allows(entry, held, business))
        {
            var missing = entry.Required.Where(permission => !held.Contains(permission, StringComparer.Ordinal)
                && !(business is not null && AssistantAccessPolicy.Holds(business, permission))).ToArray();
            var label = missing.Length > 0 ? string.Join(" + ", missing.Select(PermissionTexts.Permission)) : PermissionLabel(entry);
            if (label is not null)
                return string.Format(culture, CompositeFormat.Parse(Text("MissingPermission")), label);
        }
        return string.Format(culture, CompositeFormat.Parse(Text("InApp")), entry.Area);
    }

    private static bool Allows(Entry entry, IReadOnlyList<string> held, BusinessPermissions? business)
    {
        bool Matches(IReadOnlyList<string> granted) => entry.Required.All(permission => granted.Contains(permission, StringComparer.Ordinal))
            && (entry.AnyOf.Count == 0 || entry.AnyOf.Any(permission => granted.Contains(permission, StringComparer.Ordinal)));
        return Matches(held) || (business is not null && entry.Required.Concat(entry.AnyOf).Any(Permissions.CompanyScoped.Contains)
            && business.ByCompany.Values.Any(Matches));
    }

    private async Task<string?> ActiveModelAsync(Access access, CancellationToken ct)
    {
        var organization = access == Access.Business ? await settings.FindOrganizationAsync(ct) : null;
        var id = organization?.ModelId ?? (await settings.FindPlatformAsync(ct)).DefaultModelId;
        return (await models.ListAllAsync(ct)).FirstOrDefault(model => model.Id == id && model.IsActive)?.ProviderModelId;
    }

    private static string? PermissionLabel(Entry entry)
    {
        var labels = entry.Required.Select(PermissionTexts.Permission).ToList();
        if (entry.AnyOf.Count > 0) labels.Add(string.Join(" / ", entry.AnyOf.Select(PermissionTexts.Permission)));
        return labels.Count == 0 ? null : string.Join(" + ", labels);
    }

    private static string Text(string key) => AssistantTexts.Get("Catalog." + key);

    private IEnumerable<Entry> Entries(Access access)
    {
        var culture = CultureInfo.CurrentUICulture;
        var language = culture.TwoLetterISOLanguageName == "en" ? "en" : "es";
        var how = CompositeFormat.Parse(Text("How"));
        foreach (var article in help.Catalog.Where(row => row.Accesses.Contains(access)))
        {
            var title = article.Titles[language];
            yield return new("explain", article.TopicKey, 1, Text("Help"), string.Format(culture, how, title),
                title, article.RequiredModules, article.Permission is null ? [] : [article.Permission], article.AnyOfPermissions,
                CapabilityExposure.Organization, article.ForIntegrations);
        }
        foreach (var source in reads)
            foreach (var read in source.Capabilities)
            {
                if (read.Access is { } requested && access != requested || read.Requires?.Invoke() == false
                    || read.Key is "assistant_catalog" or "help_article") continue;
                var prefix = $"Read.{read.Key}@{read.Version}";
                yield return new("read", read.Key, read.Version, Area(source.Texts, prefix),
                    CapabilityTexts.ReadExample(source, read, culture), source.Texts.GetString(prefix + ".CatalogDescription", culture)
                        ?? CapabilityTexts.ReadSubject(source, read, culture),
                    read.Modules, read.PermissionsFor(access), read.AnyOfPermissions ?? [], read.Exposure, true);
            }
        foreach (var report in reports.All.Where(row => row.Access == access))
            yield return new("report", report.Key, report.Version, Area(report.Texts, "Report." + report.Id),
                ReportTexts.Example(report, culture) ?? ReportTexts.Name(report, culture),
                report.Texts.GetString("Report." + report.Id + ".CatalogDescription", culture) ?? ReportTexts.Name(report, culture),
                report.Module is null ? [] : [report.Module], report.Permissions, [], report.Exposure, true);
        foreach (var source in actions)
            foreach (var action in source.Definitions.Where(row => AssistantActionCatalog.IsOfAccess(row.Requirement.Kind, access)))
            {
                var alternatives = new[] { action.Requirement.Permission, action.Requirement.OrganizationPermission }.OfType<string>().ToArray();
                yield return new("action", action.Id, action.Version, Area(source.Texts, "Action." + action.Key),
                    source.Texts.GetString(ActionTexts.ExampleKey(action), culture) ?? action.Id,
                    source.Texts.GetString("Action." + action.Key + ".CatalogDescription", culture)
                        ?? source.Texts.GetString(ActionTexts.DescriptionKey(action), culture) ?? action.Id,
                    action.Modules, [], alternatives, action.Exposure, source is IAssistantActionSaveSource, action);
            }

        static string Area(ResourceManager texts, string prefix) => texts.GetString(prefix + ".Area", CultureInfo.CurrentUICulture) ?? Text("Other");
    }

    private sealed record Entry(string Kind, string Key, int Version, string Area, string Example, string Description,
        IReadOnlyList<string> Modules, IReadOnlyList<string> Required, IReadOnlyList<string> AnyOf, CapabilityExposure Exposure,
        bool Mcp, AssistantActionDefinition? Action = null);
}

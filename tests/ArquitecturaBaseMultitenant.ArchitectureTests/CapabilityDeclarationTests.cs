using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Control estructural de las declaraciones del catálogo de capacidades (Base de IA, E1a):
/// exposición obligatoria por canal (`my_*` exige `Person`, `platform_*` exige `Platform`/`PlatformWithoutPeople`),
/// rutas declaradas existentes cuyos permisos y módulos quedan cubiertos por la capacidad, permisos de empresa con
/// `companyId` o `CompanyDimension`, acciones de Plataforma solo con `ConfirmIn.Screen` y cerradas fuera de la web,
/// y acciones `Self` nunca en MCP.
/// </summary>
public sealed partial class CapabilityDeclarationTests
{
    private static readonly Assembly ApplicationAssembly = typeof(IReadCapabilitySource).Assembly;
    private static readonly Assembly InfrastructureAssembly = Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure");

    private static readonly Lazy<RouteAction[]> ApiRoutes = new(() => typeof(ControllerResultExtensions).Assembly.GetTypes()
        .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsSubclassOf(typeof(ControllerBase)))
        .SelectMany(RoutesOf)
        .ToArray());

    [Fact]
    public void Every_read_capability_declares_valid_exposure_routes_and_company_scope()
    {
        var reads = DeclaredReads();
        Assert.NotEmpty(reads);
        Assert.Empty(reads.SelectMany(read => ReadViolations(read, ApiRoutes.Value)));
    }

    [Fact]
    public void Shared_catalog_requires_the_gate_of_each_access_and_cannot_substitute_another_gate()
    {
        var catalog = Assert.Single(DeclaredReads(), read => read.Key == "assistant_catalog");
        Assert.Empty(catalog.PermissionsFor(Access.Consumer));
        Assert.Equal([Permissions.Assistant.Use], catalog.PermissionsFor(Access.Business));
        Assert.Equal([PlatformPermissions.Assistant.Use], catalog.PermissionsFor(Access.Platform));
        Assert.False(catalog.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
        // Por WhatsApp es la forma de alcanzar lo que no entró en la selección corta de cada llamada.
        Assert.True(catalog.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Business));
        Assert.False(catalog.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Consumer));
        var incomplete = catalog with { AccessPermissions = new Dictionary<Access, string> { [Access.Business] = Permissions.Assistant.Use } };
        var violation = Assert.Single(ReadViolations(incomplete, ApiRoutes.Value));
        Assert.Contains(PlatformPermissions.Assistant.Use, violation, StringComparison.Ordinal);
    }

    [Fact]
    public void Personal_data_export_is_neither_a_read_nor_a_report_nor_an_action_on_any_channel()
    {
        var routes = DeclaredReads().SelectMany(read => read.Routes)
            .Concat(DeclaredDatasets().SelectMany(dataset => dataset.Routes))
            .Concat(DeclaredActions().Select(action => action.SaveRoute));
        Assert.DoesNotContain(routes, route => route.Contains("api/me/data-export", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Every_report_dataset_declares_valid_exposure_routes_and_company_scope()
    {
        var datasets = DeclaredDatasets();
        Assert.NotEmpty(datasets);
        Assert.Empty(datasets.SelectMany(dataset => DatasetViolations(dataset, ApiRoutes.Value)));
    }

    [Fact]
    public void Every_action_declares_valid_confirm_in_and_exposure_for_its_requirement()
    {
        var actions = DeclaredActions();
        Assert.NotEmpty(actions);
        Assert.Empty(actions.SelectMany(ActionExposureViolations));
    }

    [Fact]
    public void Every_button_action_open_to_a_linked_channel_can_be_saved_by_the_server()
    {
        var writers = typeof(ControllerResultExtensions).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IAssistantActionWriter).IsAssignableFrom(type))
            .Select(type => type.GetConstructors().Single())
            .Select(constructor => (IAssistantActionWriter)constructor.Invoke(new object?[constructor.GetParameters().Length]))
            .ToArray();
        // Una ruta con dos escritores tira una excepción al guardar, en lugar de guardar.
        Assert.Empty(writers.SelectMany(writer => writer.SaveRoutes).GroupBy(route => route, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key));
        Assert.Empty(ButtonActionsWithoutWriter(DeclaredActions(), writers));
        // Sin escritores, el control marca las acciones que hoy se confirman con un botón.
        Assert.NotEmpty(ButtonActionsWithoutWriter(DeclaredActions(), []));
    }

    private static IEnumerable<string> ButtonActionsWithoutWriter(IEnumerable<AssistantActionDefinition> actions,
        IReadOnlyCollection<IAssistantActionWriter> writers) =>
        actions.Where(action => action.ConfirmIn == AssistantActionConfirmIn.Chat
                && action.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Business)
                && !writers.Any(writer => writer.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal)))
            .Select(action => $"{action.Key}: se confirma con un botón y no tiene un ActionWriter para «{action.SaveRoute}»");

    [Fact]
    public void Every_read_dataset_and_action_has_bilingual_area_texts_and_no_central_read_duplicates()
    {
        var violations = new List<string>();
        var cultures = new[] { SpanishCulture, EnglishCulture };
        var assistantResx = Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Application",
            "Modules", "Assistant", "Resources", "Assistant.resx");
        var mcpResx = Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Api",
            "Modules", "Integrations", "Mcp", "McpTexts.resx");
        var assistantXml = File.Exists(assistantResx) ? File.ReadAllText(assistantResx) : string.Empty;
        var mcpXml = File.Exists(mcpResx) ? File.ReadAllText(mcpResx) : string.Empty;

        foreach (var source in CreateSources<IReadCapabilitySource>(ApplicationAssembly))
        {
            foreach (var read in source.Capabilities)
            {
                var id = $"{read.Key}@{read.Version}";
                foreach (var culture in cultures)
                {
                    var lang = string.IsNullOrEmpty(culture.Name) ? "es" : culture.Name;
                    foreach (var suffix in new[] { "Description", "Subject", "Example" })
                    {
                        var key = $"Read.{id}.{suffix}";
                        if (string.IsNullOrWhiteSpace(source.Texts.GetString(key, culture)))
                            violations.Add($"{id}: falta la clave '{key}' ({lang}) en {source.GetType().Name}.Texts.");
                    }
                }
                if (assistantXml.Contains($"name=\"Tool.{read.Key}\"", StringComparison.Ordinal))
                    violations.Add($"{id}: Assistant.resx todavía conserva Tool.{read.Key}.");
                if (mcpXml.Contains($"name=\"Read.{read.Key}\"", StringComparison.Ordinal))
                    violations.Add($"{id}: McpTexts.resx todavía conserva Read.{read.Key}.");
            }
        }

        foreach (var dataset in DeclaredDatasets())
        {
            foreach (var culture in cultures)
            {
                var lang = string.IsNullOrEmpty(culture.Name) ? "es" : culture.Name;
                if (string.IsNullOrWhiteSpace(dataset.Texts.GetString($"Report.{dataset.Id}.Name", culture)))
                    violations.Add($"Dataset {dataset.Id}: falta Report.{dataset.Id}.Name ({lang}).");
                if (string.IsNullOrWhiteSpace(dataset.Texts.GetString($"Report.{dataset.Id}.Example", culture)))
                    violations.Add($"Dataset {dataset.Id}: falta Report.{dataset.Id}.Example ({lang}).");
            }
        }

        foreach (var source in CreateSources<IAssistantActionSource>(ApplicationAssembly))
        {
            foreach (var action in source.Definitions)
            {
                foreach (var culture in cultures)
                {
                    var lang = string.IsNullOrEmpty(culture.Name) ? "es" : culture.Name;
                    foreach (var suffix in new[] { "Name", "Description", "Example" })
                    {
                        var key = $"Action.{action.Key}.{suffix}";
                        if (string.IsNullOrWhiteSpace(source.Texts.GetString(key, culture)))
                            violations.Add($"Acción {action.Key}: falta '{key}' ({lang}) en {source.GetType().Name}.Texts.");
                    }
                }
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void Detector_rejects_bad_read_dataset_and_action_declarations()
    {
        var badPersonal = new ReadCapability("my_secrets", 1, Access.Consumer, [], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/does-not-exist"],
            Screen = "personal.home",
        };
        var badCompanyRead = new ReadCapability("org_company_missing_param", 1, Access.Business, [Permissions.Company.Members.Read], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/companies/{companyId}/members/paged"],
            Screen = "business.companies.members",
        };
        var underPermittedRead = new ReadCapability("org_roles_unprotected", 1, Access.Business, [], null, [])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/roles/paged"],
            Screen = "business.roles",
        };
        var badCompanyDataset = new ReportDatasetDefinition
        {
            Key = "company_members_bad",
            Version = 1,
            Access = Access.Business,
            Permissions = [Permissions.Company.Members.Read],
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/companies/{companyId}/members/paged"],
            Screen = "business.companies.members",
            Dimensions = [],
            Metrics = [new("count", ReportMetricKind.Count)],
        };
        var badPlatformDataset = new ReportDatasetDefinition
        {
            Key = "platform_people_bad",
            Version = 1,
            Access = Access.Platform,
            Permissions = [PlatformPermissions.Accounts.Read],
            Exposure = CapabilityExposure.PlatformWithoutPeople,
            Routes = ["GET api/platform/accounts/paged"],
            Screen = "platform.accounts",
            SubjectDimension = "account",
            Dimensions = [ReportDimension.Choice("account", ReportDimensionType.Uuid)],
            Metrics = [new("count", ReportMetricKind.Count)],
        };
        var badPlatformAction = new AssistantActionDefinition
        {
            Id = "tenants.approve",
            Version = 1,
            Kind = AssistantActionKind.Other,
            Requirement = AssistantActionRequirement.Platform(PlatformPermissions.Tenants.Manage),
            SaveRoute = "POST api/platform/tenants/{id}/approve",
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization,
            Screen = "platform.organizations",
        };
        var badSelfAction = new AssistantActionDefinition
        {
            Id = "reminders.create",
            Version = 1,
            Kind = AssistantActionKind.Create,
            Requirement = AssistantActionRequirement.Self(),
            SaveRoute = "POST api/reminders",
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.home",
        };

        var personalViolations = ReadViolations(badPersonal, ApiRoutes.Value).ToArray();
        Assert.Contains(personalViolations, v => v.Contains("CapabilityExposure.Person", StringComparison.Ordinal));
        Assert.Contains(personalViolations, v => v.Contains("no existe", StringComparison.Ordinal));

        var companyReadViolations = ReadViolations(badCompanyRead, ApiRoutes.Value).ToArray();
        Assert.Contains(companyReadViolations, v => v.Contains("companyId", StringComparison.Ordinal));

        var underPermittedViolations = ReadViolations(underPermittedRead, ApiRoutes.Value).ToArray();
        Assert.Contains(underPermittedViolations, v => v.Contains(Permissions.Roles.Read, StringComparison.Ordinal));

        var companyDatasetViolations = DatasetViolations(badCompanyDataset, ApiRoutes.Value).ToArray();
        Assert.Contains(companyDatasetViolations, v => v.Contains("CompanyDimension", StringComparison.Ordinal));

        var platformDatasetViolations = DatasetViolations(badPlatformDataset, ApiRoutes.Value).ToArray();
        Assert.Contains(platformDatasetViolations, v => v.Contains("SubjectDimension", StringComparison.Ordinal));

        var platformActionViolations = ActionExposureViolations(badPlatformAction).ToArray();
        Assert.Contains(platformActionViolations, v => v.Contains("ConfirmIn.Screen", StringComparison.Ordinal));
        Assert.Contains(platformActionViolations, v => v.Contains("Platform", StringComparison.Ordinal));

        var selfActionViolations = ActionExposureViolations(badSelfAction).ToArray();
        Assert.Contains(selfActionViolations, v => v.Contains("MCP", StringComparison.Ordinal));
    }

    private static IEnumerable<string> ReadViolations(ReadCapability read, IReadOnlyList<RouteAction> routes)
    {
        var key = $"{read.Key}@{read.Version}";
        if (read.Key.StartsWith("my_", StringComparison.Ordinal))
        {
            if (read.Exposure.Kind != CapabilityExposureKind.Person)
                yield return $"{key}: una lectura my_* debe declarar CapabilityExposure.Person";
            if (read.Exposure.Allows(CapabilityChannel.Mcp, read.Access))
                yield return $"{key}: una lectura my_* nunca sale por MCP";
        }

        if (read.Key.StartsWith("org_", StringComparison.Ordinal))
        {
            if (read.Access != Access.Business)
                yield return $"{key}: una lectura org_* debe ser de Access.Business";
            if (read.Exposure.Kind is CapabilityExposureKind.Platform or CapabilityExposureKind.PlatformWithoutPeople)
                yield return $"{key}: una lectura org_* no puede usar exposición de Plataforma";
        }

        if (read.Key.StartsWith("platform_", StringComparison.Ordinal))
        {
            if (read.Access != Access.Platform)
                yield return $"{key}: una lectura platform_* debe ser de Access.Platform";
            if (read.Exposure.Kind is not (CapabilityExposureKind.Platform or CapabilityExposureKind.PlatformWithoutPeople))
                yield return $"{key}: una lectura platform_* debe usar exposición de Plataforma";
        }

        if ((read.Permissions.Any(Permissions.CompanyScoped.Contains)
                || (read.AnyOfPermissions?.Any(Permissions.CompanyScoped.Contains) ?? false))
            && !read.Parameters.Any(p => p is { Name: "companyId", Type: "uuid", Required: true }))
        {
            yield return $"{key}: una lectura con permiso company.* exige parámetro obligatorio companyId (uuid)";
        }

        foreach (var violation in RouteCoverageViolations(key, read.Access, read.Permissions, read.AnyOfPermissions, read.Module, read.Routes, routes, read))
            yield return violation;
    }

    private static IEnumerable<string> DatasetViolations(ReportDatasetDefinition dataset, IReadOnlyList<RouteAction> routes)
    {
        var key = dataset.Id;
        if (dataset.Access == Access.Platform
            && dataset.Exposure.Kind is not (CapabilityExposureKind.Platform or CapabilityExposureKind.PlatformWithoutPeople))
        {
            yield return $"{key}: un dataset de Plataforma debe usar exposición de Plataforma";
        }

        if (dataset.Exposure.Kind == CapabilityExposureKind.PlatformWithoutPeople && dataset.SubjectDimension is not null)
        {
            yield return $"{key}: un dataset PlatformWithoutPeople no puede declarar SubjectDimension";
        }

        var requiresCompanyScope = dataset.Permissions.Any(Permissions.CompanyScoped.Contains);
        if (requiresCompanyScope
            && (dataset.CompanyDimension is not { } companyDimension
                || !dataset.Dimensions.Any(dimension => dimension.Key == companyDimension)))
        {
            yield return $"{key}: un dataset con permiso company.* exige CompanyDimension declarada en Dimensions";
        }

        foreach (var violation in RouteCoverageViolations(key, dataset.Access, dataset.Permissions, null, dataset.Module, dataset.Routes, routes))
            yield return violation;
    }

    private static IEnumerable<string> ActionExposureViolations(AssistantActionDefinition action)
    {
        var key = action.Key;
        if (action.Requirement.Kind == AssistantActionRequirementKind.Platform)
        {
            if (action.ConfirmIn != AssistantActionConfirmIn.Screen)
                yield return $"{key}: una acción de Plataforma solo admite ConfirmIn.Screen";
            if (action.Exposure.Kind != CapabilityExposureKind.Platform
                || action.Exposure.Allows(CapabilityChannel.WhatsApp, Access.Platform)
                || action.Exposure.Allows(CapabilityChannel.Mcp, Access.Platform))
                yield return $"{key}: una acción de Plataforma debe usar CapabilityExposure.Platform y quedar cerrada fuera de la web";
        }

        if (action.Requirement.Kind == AssistantActionRequirementKind.Self)
        {
            if (action.Exposure.Kind != CapabilityExposureKind.Person || action.Exposure.Allows(CapabilityChannel.Mcp, Access.Business))
                yield return $"{key}: una acción Self debe usar CapabilityExposure.Person y nunca salir por MCP";
        }

        if (action.Requirement.Kind == AssistantActionRequirementKind.Consumer)
        {
            if (action.Exposure.Kind != CapabilityExposureKind.Person || action.Exposure.Allows(CapabilityChannel.Mcp, Access.Consumer))
                yield return $"{key}: una acción Consumer debe usar CapabilityExposure.Person y nunca salir por MCP";
        }
    }

    [Fact]
    public void Read_capabilities_must_cover_at_least_one_organization_alternative_on_every_path()
    {
        var routes = RoutesOf(typeof(AlternativeProbe)).ToArray();
        IEnumerable<string> Violations(string[] required, string[]? choices = null) =>
            RouteCoverageViolations("probe", Access.Business, required, choices, null, ["GET api/probe"], routes);

        Assert.Empty(Violations([Permissions.Users.Read]));
        Assert.Empty(Violations([Permissions.Roles.Read]));
        Assert.Empty(Violations([], [Permissions.Users.Read, Permissions.Roles.Read]));
        Assert.Single(Violations([], [Permissions.Users.Read, Permissions.Companies.Read]));
        Assert.Single(Violations([]));
    }

    [Route("api/probe")]
    [Access(Access.Business)]
    private sealed class AlternativeProbe : ControllerBase
    {
        [HttpGet]
        [HasAnyPermission(Permissions.Users.Read, Permissions.Roles.Read)]
        public static OkResult Read() => new();
    }

    private static IEnumerable<string> RouteCoverageViolations(string key, Access? access, IReadOnlyList<string> permissions,
        IReadOnlyList<string>? anyOfPermissions, string? module, IReadOnlyList<string> declaredRoutes, IReadOnlyList<RouteAction> apiRoutes,
        ReadCapability? read = null)
    {
        var effectiveAnyOf = anyOfPermissions is { Count: > 0 }
            ? anyOfPermissions.Select(permission => EffectiveOf([permission])).ToArray()
            : null;

        foreach (var declared in declaredRoutes)
        {
            var route = Find(declared, apiRoutes);
            if (route is null)
            {
                yield return $"{key}: la ruta declarada ({declared}) no existe en la API";
                continue;
            }

            var routeAccess = (route.Method.GetCustomAttribute<AccessAttribute>(inherit: true)
                ?? route.Controller.GetCustomAttribute<AccessAttribute>(inherit: true))?.Allowed ?? [];
            if (access is { } requiredAccess && !routeAccess.Contains(requiredAccess))
                yield return $"{key}: la ruta {declared} no admite el acceso {requiredAccess}";
            var effectivePermissions = EffectiveOf(read is not null && routeAccess is [var only]
                ? read.PermissionsFor(only) : permissions);

            var gates = Declared<FeatureGateAttribute>(route).SelectMany(gate => gate.Features).ToHashSet(StringComparer.Ordinal);
            if (gates.Any(gate => gate != module && read?.AlsoRequires.Contains(gate, StringComparer.Ordinal) != true))
                yield return $"{key}: la ruta {declared} exige módulo [{string.Join(", ", gates)}] que la capacidad no declara";

            foreach (var attr in Declared<HasPermissionAttribute>(route))
                if (!Covers(effectivePermissions, effectiveAnyOf, attr.Permission))
                    yield return $"{key}: la ruta {declared} exige el permiso {attr.Permission}";

            foreach (var attr in Declared<HasAnyPermissionAttribute>(route))
                if (!CoversAny(effectivePermissions, effectiveAnyOf, attr.Permission, attr.Alternative))
                    yield return $"{key}: la ruta {declared} exige {attr.Permission} o {attr.Alternative}";

            foreach (var attr in Declared<HasCompanyPermissionAttribute>(route))
            {
                var ok = CoversAny(effectivePermissions, effectiveAnyOf, attr.Permission, attr.OrganizationPermission);
                if (!ok)
                    yield return $"{key}: la ruta {declared} exige el permiso de empresa {attr.Permission}";
            }

            foreach (var attr in Declared<HasPlatformPermissionAttribute>(route))
                if (!Covers(effectivePermissions, effectiveAnyOf, attr.Permission))
                    yield return $"{key}: la ruta {declared} exige el permiso de Plataforma {attr.Permission}";
        }
    }

    private static bool Covers(HashSet<string> effectivePermissions, HashSet<string>[]? effectiveAnyOf, string required) =>
        effectivePermissions.Contains(required)
        || (effectiveAnyOf is { Length: > 0 } && effectiveAnyOf.All(choice => choice.Contains(required)));

    private static bool CoversAny(HashSet<string> effectivePermissions, HashSet<string>[]? effectiveAnyOf, string required, string? alternative) =>
        effectivePermissions.Contains(required)
        || (alternative is not null && effectivePermissions.Contains(alternative))
        || (effectiveAnyOf is { Length: > 0 } && effectiveAnyOf.All(choice =>
            choice.Contains(required) || (alternative is not null && choice.Contains(alternative))));

    private static HashSet<string> EffectiveOf(IEnumerable<string> permissions)
    {
        var list = permissions.ToArray();
        var effective = new HashSet<string>(Permissions.Inclusions.Effective(list.Where(Permissions.All.Contains)), StringComparer.Ordinal);
        effective.UnionWith(PlatformPermissions.Inclusions.Effective(list.Where(PlatformPermissions.All.Contains)));
        effective.UnionWith(list);
        return effective;
    }

    private static ReadCapability[] DeclaredReads() =>
        CreateSources<IReadCapabilitySource>(ApplicationAssembly)
            .SelectMany(source => source.Capabilities)
            .ToArray();

    private static ReportDatasetDefinition[] DeclaredDatasets() =>
        CreateSources<IReportDatasetSource>(InfrastructureAssembly)
            .SelectMany(source => source.Datasets)
            .ToArray();

    private static AssistantActionDefinition[] DeclaredActions() =>
        CreateSources<IAssistantActionSource>(ApplicationAssembly)
            .SelectMany(source => source.Definitions)
            .ToArray();

    private static IEnumerable<T> CreateSources<T>(Assembly assembly) =>
        assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false }
                && typeof(T).IsAssignableFrom(type)
                && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
            .Select(type =>
            {
                var ctor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single();
                return (T)ctor.Invoke(new object?[ctor.GetParameters().Length]);
            });

    private static T[] Declared<T>(RouteAction route) where T : Attribute =>
        [.. route.Controller.GetCustomAttributes<T>(inherit: true), .. route.Method.GetCustomAttributes<T>(inherit: true)];

    private static IEnumerable<RouteAction> RoutesOf(Type controller)
    {
        var prefixes = controller.GetCustomAttributes<RouteAttribute>(inherit: true)
            .Select(route => route.Template)
            .DefaultIfEmpty(string.Empty)
            .ToArray();
        return controller.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public)
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>(inherit: true)
                .SelectMany(http => http.HttpMethods.SelectMany(verb => prefixes.Select(prefix =>
                    new RouteAction(verb, Combine(prefix, http.Template), controller, method)))));
    }

    private static RouteAction? Find(string declared, IReadOnlyList<RouteAction> routes)
    {
        var parts = declared.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2) return null;
        var template = Normalize(parts[1]);
        var matches = routes.Where(route => route.Verb == parts[0] && route.Template == template).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static string Combine(string prefix, string? template) => Normalize(template switch
    {
        null or "" => prefix,
        _ when template.StartsWith('/') || template.StartsWith("~/", StringComparison.Ordinal) => template.TrimStart('~'),
        _ => $"{prefix}/{template}",
    });

    private static string Normalize(string template) =>
        RouteParameter().Replace(template.Trim('/'), parameter => "{" + parameter.Groups["name"].Value + "}").ToLowerInvariant();

    [GeneratedRegex(@"\{\**(?<name>[A-Za-z0-9_]+)[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteParameter();

    private sealed record RouteAction(string Verb, string Template, Type Controller, MethodInfo Method);
}

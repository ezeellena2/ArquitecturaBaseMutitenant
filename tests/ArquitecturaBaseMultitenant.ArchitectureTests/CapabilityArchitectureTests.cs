using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// El catálogo de capacidades (ADR 0074, enmienda del 2026-12-05): cada área declara sus lecturas en una <c>ReadSource</c> y sus
/// datasets en una <c>DatasetSource</c>, con el sufijo de <c>capas-y-flujo.md</c>; ninguna fuente de un área ni el núcleo del
/// catálogo lee a través del módulo del Asistente, que es solo un canal; toda fuente está registrada (una sin registrar no la ve
/// ningún canal), y ningún dataset ni el motor de reportes arma SQL en texto (ADR 0053).
/// </summary>
public sealed partial class CapabilityArchitectureTests
{
    private const string AssistantModule = "Assistant";
    private const string AssistantDomain = "ArquitecturaBaseMultitenant.Domain.Assistant.";
    private const string ReadSourceSuffix = "ReadSource";
    private const string DatasetSourceSuffix = "DatasetSource";
    private const string ScreenSourceSuffix = "ScreenSource";
    private const string RegisterDataset = "AddReportDataset";
    private const string CatalogHeading = "**Sufijos de las fuentes del catálogo**";

    // El núcleo del catálogo: lo consume también el MCP, sin el Asistente.
    private static readonly string[] CatalogCoreNamespaces =
    [
        "ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities",
        "ArquitecturaBaseMultitenant.Application.Models.Capabilities",
        "ArquitecturaBaseMultitenant.Application.Services.Capabilities",
        "ArquitecturaBaseMultitenant.Domain.Capabilities",
        "ArquitecturaBaseMultitenant.Infrastructure.Capabilities",
        "ArquitecturaBaseMultitenant.Infrastructure.Reports",
    ];

    private static readonly string[] RegisterMethods = ["AddScoped", "AddTransient", "AddSingleton"];

    // Lo que arma o corre SQL en texto: las consultas crudas de EF y los comandos de ADO.NET.
    private static readonly string[] RawSqlMethodPrefixes = ["FromSql", "ExecuteSql", "SqlQuery"];
    private static readonly string[] RawSqlTypes =
    [
        "System.Data.Common.DbCommand", "System.Data.Common.DbConnection", "System.Data.IDbCommand",
        "Npgsql.NpgsqlCommand", "Npgsql.NpgsqlConnection", "Npgsql.NpgsqlDataSource",
    ];

    private static readonly Assembly[] SourceAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
    ];

    private static readonly Lazy<CallSites.Call[]> SourceCalls = new(() => [.. SourceAssemblies.SelectMany(CallSites.Calls)]);

    [Fact]
    public void Every_source_has_the_suffix_of_its_port()
    {
        var reads = ConcreteImplementations(typeof(IReadCapabilitySource), SourceAssemblies);
        var datasets = ConcreteImplementations(typeof(IReportDatasetSource), SourceAssemblies);
        var screens = ConcreteImplementations(typeof(IAssistantScreenSource), SourceAssemblies);
        Assert.NotEmpty(reads);
        Assert.NotEmpty(datasets);
        Assert.NotEmpty(screens);

        var wrong = reads.Where(type => !type.Name.EndsWith(ReadSourceSuffix, StringComparison.Ordinal))
            .Concat(datasets.Where(type => !type.Name.EndsWith(DatasetSourceSuffix, StringComparison.Ordinal)))
            .Concat(screens.Where(type => !type.Name.EndsWith(ScreenSourceSuffix, StringComparison.Ordinal)))
            .Select(type => type.FullName);

        Assert.Empty(wrong);
    }

    [Fact]
    public void The_layers_rule_lists_the_catalog_source_suffixes()
    {
        // La ficha tiene un tope de líneas: los tres sufijos van en una oración, después de su título en negrita.
        var lines = File.ReadAllLines(Path.Combine(SolutionRoot.FullPath, "docs", "rules", "capas-y-flujo.md"));
        var line = lines.FirstOrDefault(candidate => candidate.Contains(CatalogHeading, StringComparison.Ordinal));
        Assert.True(line is not null, $"capas-y-flujo.md no tiene la lista {CatalogHeading}.");

        var suffixes = SourceSuffix().Matches(line[line.IndexOf(CatalogHeading, StringComparison.Ordinal)..])
            .Select(match => match.Groups["suffix"].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        Assert.Equal([DatasetSourceSuffix, ReadSourceSuffix, ScreenSourceSuffix], suffixes);
    }

    [Fact]
    public void Area_sources_and_the_catalog_core_do_not_read_through_the_assistant_module()
    {
        var owners = SourceAssemblies.SelectMany(assembly => assembly.GetTypes())
            .Where(type => IsCatalogCore(type)
                || typeof(IReadCapabilitySource).IsAssignableFrom(type)
                || typeof(IReportDatasetSource).IsAssignableFrom(type)
                || typeof(IAssistantScreenSource).IsAssignableFrom(type))
            .Select(type => type.FullName!)
            .ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(owners);

        var violations = AssistantReferences(SourceAssemblies.SelectMany(CallSites.TypeUses), owners);

        Assert.True(violations.Length == 0, "Fuentes o núcleo del catálogo que usan el módulo del Asistente:"
            + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Detector_rejects_an_area_source_that_uses_the_assistant_module()
    {
        HashSet<string> owners =
        [
            "ArquitecturaBaseMultitenant.Application.Services.Roles.RoleReadSource",
            "ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities.HelpArticleReadSource",
        ];
        CallSites.TypeUse[] uses =
        [
            new(owners.First(), "ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.AssistantToolCatalog"),
            new(owners.First(), "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantErrors"),
            new(owners.First(), "ArquitecturaBaseMultitenant.Application.Models.Capabilities.CapabilityValue`1"),
            new(owners.Last(), "ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.AssistantToolCatalog"),
            new("ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services.Other",
                "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantErrors"),
        ];

        Assert.Equal(
            [
                "ArquitecturaBaseMultitenant.Application.Services.Roles.RoleReadSource -> ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.AssistantToolCatalog",
                "ArquitecturaBaseMultitenant.Application.Services.Roles.RoleReadSource -> ArquitecturaBaseMultitenant.Domain.Assistant.AssistantErrors",
            ],
            AssistantReferences(uses, owners));
    }

    [Fact]
    public void Every_source_is_registered()
    {
        var unregistered = Unregistered(
            ConcreteImplementations(typeof(IReadCapabilitySource), SourceAssemblies),
            ConcreteImplementations(typeof(IReportDatasetSource), SourceAssemblies),
            ConcreteImplementations(typeof(IAssistantScreenSource), SourceAssemblies),
            SourceCalls.Value);

        Assert.True(unregistered.Length == 0, "Fuentes del catálogo sin registrar:"
            + Environment.NewLine + string.Join(Environment.NewLine, unregistered));
    }

    [Fact]
    public void Detector_rejects_an_unregistered_source()
    {
        var probes = typeof(CapabilityArchitectureTests).Assembly;
        Type[] reads = [typeof(ProbeRegisteredReadSource), typeof(ProbeOrphanReadSource)];
        Type[] datasets = [typeof(ProbeRegisteredDatasetSource), typeof(ProbeOrphanDatasetSource), typeof(ProbeLooseDatasetSource)];
        Type[] screens = [typeof(ProbeRegisteredScreenSource), typeof(ProbeOrphanScreenSource)];

        var unregistered = Unregistered(reads, datasets, screens, CallSites.Calls(probes));

        Assert.Equal(
            [
                typeof(ProbeLooseDatasetSource).FullName!,
                typeof(ProbeOrphanDatasetSource).FullName!,
                typeof(ProbeOrphanReadSource).FullName!,
                typeof(ProbeOrphanScreenSource).FullName!,
            ],
            unregistered);
    }

    [Fact]
    public void No_dataset_source_nor_the_report_engine_builds_sql_in_text()
    {
        var owners = ConcreteImplementations(typeof(IReportDatasetSource), SourceAssemblies)
            .Select(type => type.FullName!)
            .Concat(SourceAssemblies.SelectMany(assembly => assembly.GetTypes())
                .Where(type => type.Namespace == "ArquitecturaBaseMultitenant.Infrastructure.Reports")
                .Select(type => type.FullName!))
            .ToHashSet(StringComparer.Ordinal);

        var violations = RawSqlUses(SourceCalls.Value, SourceAssemblies.SelectMany(CallSites.TypeUses), owners);

        Assert.True(violations.Length == 0, "SQL en texto en un dataset o en el motor de reportes:"
            + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Detector_rejects_a_dataset_source_with_raw_sql()
    {
        var probes = typeof(CapabilityArchitectureTests).Assembly;
        HashSet<string> owners = [typeof(ProbeRawSqlDatasetSource).FullName!, typeof(ProbeRegisteredDatasetSource).FullName!];

        var violations = RawSqlUses(CallSites.Calls(probes), CallSites.TypeUses(probes), owners);

        Assert.Equal(
            [
                $"{typeof(ProbeRawSqlDatasetSource).FullName} -> {typeof(ProbeRawSql).FullName}.{nameof(ProbeRawSql.FromSqlRaw)}",
                $"{typeof(ProbeRawSqlDatasetSource).FullName} -> {typeof(ProbeRawSql).FullName}.{nameof(ProbeRawSql.SqlQueryRaw)}",
                $"{typeof(ProbeRawSqlDatasetSource).FullName} -> System.Data.Common.DbCommand",
            ],
            violations);
    }

    private static Type[] ConcreteImplementations(Type port, IEnumerable<Assembly> assemblies) =>
    [
        .. assemblies.SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && port.IsAssignableFrom(type)
                && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)),
    ];

    private static bool IsCatalogCore(Type type) =>
        type.Namespace is { } name && CatalogCoreNamespaces.Any(core =>
            name == core || name.StartsWith(core + ".", StringComparison.Ordinal));

    private static bool IsAssistant(string type) =>
        InstalledModules.ModuleOf(type) == AssistantModule || type.StartsWith(AssistantDomain, StringComparison.Ordinal);

    private static string[] AssistantReferences(IEnumerable<CallSites.TypeUse> uses, HashSet<string> owners) =>
    [
        .. uses.Where(use => owners.Contains(use.Owner) && !IsAssistant(use.Owner) && IsAssistant(use.Type))
            .Select(use => $"{use.Owner} -> {use.Type}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>
    /// Una lectura se registra como <c>IReadCapabilitySource</c> (<c>AddScoped&lt;IReadCapabilitySource, X&gt;</c>); un dataset,
    /// con <c>AddReportDataset&lt;X&gt;</c>, que lo registra también como su consulta base para el motor.
    /// </summary>
    private static string[] Unregistered(IEnumerable<Type> reads, IEnumerable<Type> datasets,
        IEnumerable<Type> screens, IEnumerable<CallSites.Call> calls)
    {
        var registeredReads = new HashSet<string>(StringComparer.Ordinal);
        var registeredDatasets = new HashSet<string>(StringComparer.Ordinal);
        var registeredScreens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var call in calls)
        {
            if (call.GenericArguments is [var port, var implementation]
                && RegisterMethods.Contains(call.Method, StringComparer.Ordinal))
            {
                if (port == typeof(IReadCapabilitySource).FullName)
                    registeredReads.Add(implementation.Replace('/', '+'));
                else if (port == typeof(IAssistantScreenSource).FullName)
                    registeredScreens.Add(implementation.Replace('/', '+'));
            }
            else if (call.GenericArguments is [var dataset] && call.Method == RegisterDataset)
            {
                registeredDatasets.Add(dataset.Replace('/', '+'));
            }
        }

        return
        [
            .. reads.Where(type => !registeredReads.Contains(type.FullName!))
                .Concat(datasets.Where(type => !registeredDatasets.Contains(type.FullName!)))
                .Concat(screens.Where(type => !registeredScreens.Contains(type.FullName!)))
                .Select(type => type.FullName!)
                .Order(StringComparer.Ordinal),
        ];
    }

    private static string[] RawSqlUses(IEnumerable<CallSites.Call> calls, IEnumerable<CallSites.TypeUse> uses, HashSet<string> owners) =>
    [
        .. calls.Where(call => owners.Contains(call.Owner)
                && RawSqlMethodPrefixes.Any(prefix => call.Method.StartsWith(prefix, StringComparison.Ordinal)))
            .Select(call => $"{call.Owner} -> {call.DeclaringType.Replace('/', '+')}.{call.Method}")
            .Concat(uses.Where(use => owners.Contains(use.Owner) && RawSqlTypes.Contains(use.Type, StringComparer.Ordinal))
                .Select(use => $"{use.Owner} -> {use.Type}"))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal),
    ];

    // Un sufijo es una palabra entre comillas invertidas que empieza en mayúscula y termina en Source, sin el nombre del puerto.
    [GeneratedRegex(@"`(?<suffix>[A-Z][a-z]+Source)`", RegexOptions.CultureInvariant)]
    private static partial Regex SourceSuffix();
}

#pragma warning disable CA1812, CA1822 // Sondas del detector: se leen por IL y por reflexión, nunca se instancian.
internal class ProbeRegisteredReadSource : IReadCapabilitySource
{
    public IReadOnlyList<ReadCapability> Capabilities => [];
    public System.Resources.ResourceManager Texts => throw new NotSupportedException();

    public Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class ProbeOrphanReadSource : ProbeRegisteredReadSource;

internal class ProbeRegisteredDatasetSource : IReportDatasetSource
{
    public IReadOnlyList<ReportDatasetDefinition> Datasets => [];
}

internal sealed class ProbeOrphanDatasetSource : ProbeRegisteredDatasetSource;

// Registrado solo como IReportDatasetSource: el motor no tendría su consulta base.
internal sealed class ProbeLooseDatasetSource : ProbeRegisteredDatasetSource;

internal sealed class ProbeRawSqlDatasetSource : ProbeRegisteredDatasetSource
{
    public static object Read(System.Data.Common.DbCommand command) =>
        (ProbeRawSql.FromSqlRaw("select 1"), ProbeRawSql.SqlQueryRaw("select 2"), command.CommandText);
}

internal static class ProbeRawSql
{
    public static int FromSqlRaw(string sql) => sql.Length;

    public static int SqlQueryRaw(string sql) => sql.Length;
}

internal class ProbeRegisteredScreenSource : IAssistantScreenSource
{
    public IReadOnlyList<AssistantScreen> Screens => [];
    public System.Resources.ResourceManager Texts => throw new NotSupportedException();
}

internal sealed class ProbeOrphanScreenSource : ProbeRegisteredScreenSource;

internal static class ProbeCapabilityRegistration
{
    public static IServiceCollection Register(IServiceCollection services)
    {
        services.AddScoped<IReadCapabilitySource, ProbeRegisteredReadSource>();
        services.AddScoped<IReportDatasetSource, ProbeLooseDatasetSource>();
        services.AddScoped<IAssistantScreenSource, ProbeRegisteredScreenSource>();
        return services.AddReportDataset<ProbeRegisteredDatasetSource>();
    }

    private static IServiceCollection AddReportDataset<TSource>(this IServiceCollection services)
        where TSource : class, IReportDatasetSource =>
        services.AddScoped<IReportDatasetSource, TSource>();
}
#pragma warning restore CA1812, CA1822

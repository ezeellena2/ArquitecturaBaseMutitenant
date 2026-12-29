using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Api.OpenApi;

/// <summary>
/// Publica la matriz viva de capacidades (lecturas, reportes y acciones con sus canales, permisos, confirmación y exclusiones)
/// en <c>docs/contracts/assistant-capabilities.json</c> al compilar, para que cualquier cambio de canal quede visible en el PR.
/// </summary>
internal static class AssistantCapabilityContractWriter
{
    internal const string FileName = "assistant-capabilities.json";

    private static readonly CapabilityChannel[] AllChannels =
    [
        CapabilityChannel.Assistant,
        CapabilityChannel.WhatsApp,
        CapabilityChannel.Mcp,
    ];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    internal static string Render(IEnumerable<IReadCapabilitySource> reads, IEnumerable<IReportDatasetSource> datasets,
        IEnumerable<IAssistantActionSource> actions) => JsonSerializer.Serialize(new
        {
            reads = reads.SelectMany(source => source.Capabilities)
            .OrderBy(read => read.Key, StringComparer.Ordinal).ThenBy(read => read.Version)
            .Select(ProjectRead),
            reports = datasets.SelectMany(source => source.Datasets)
            .OrderBy(dataset => dataset.Key, StringComparer.Ordinal).ThenBy(dataset => dataset.Version)
            .Select(ProjectReport),
            actions = actions.SelectMany(source => source.Definitions)
            .OrderBy(action => action.Id, StringComparer.Ordinal).ThenBy(action => action.Version)
            .Select(ProjectAction),
        }, Options) + "\n";

    internal static void Write(IServiceCollection services, string directory)
    {
        var reads = Instantiate<IReadCapabilitySource>(services);
        var datasets = Instantiate<IReportDatasetSource>(services);
        var actions = Instantiate<IAssistantActionSource>(services);
        File.WriteAllText(Path.Combine(directory, FileName), Render(reads, datasets, actions));
    }

    private static T[] Instantiate<T>(IServiceCollection services) =>
        services.Select(descriptor => descriptor.ImplementationType ?? descriptor.ServiceType)
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(T).IsAssignableFrom(type))
            .Distinct()
            .Select(type =>
            {
                var ctor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single();
                return (T)ctor.Invoke(new object?[ctor.GetParameters().Length]);
            })
            .ToArray();

    private static object ProjectRead(ReadCapability read) => new
    {
        read.Key,
        read.Version,
        read.Access,
        read.Module,
        alsoRequires = read.AlsoRequires.Count > 0 ? read.AlsoRequires : null,
        read.Permissions,
        read.AccessPermissions,
        read.AnyOfPermissions,
        read.Routes,
        screen = ProjectScreen(read.Screen),
        exposure = read.Exposure.Kind,
        channels = ChannelsOf(read.Exposure, read.Access),
    };

    private static object ProjectReport(ReportDatasetDefinition dataset) => new
    {
        dataset.Key,
        dataset.Version,
        dataset.Access,
        dataset.Module,
        dataset.Permissions,
        dataset.ExportPermission,
        dataset.CompanyDimension,
        dataset.Routes,
        screen = ProjectScreen(dataset.Screen),
        exposure = dataset.Exposure.Kind,
        channels = ChannelsOf(dataset.Exposure, dataset.Access),
    };

    private static object ProjectAction(AssistantActionDefinition action) => new
    {
        action.Id,
        action.Version,
        action.Kind,
        access = ActionAccessOf(action.Requirement.Kind),
        action.Module,
        alsoRequires = action.AlsoRequires.Count > 0 ? action.AlsoRequires : null,
        action.Requirement,
        action.SaveRoute,
        action.Confirmation,
        action.ConfirmIn,
        action.Screen,
        exposure = action.Exposure.Kind,
        channels = ChannelsOf(action.Exposure, ActionAccessOf(action.Requirement.Kind)),
    };

    private static object? ProjectScreen(CapabilityScreen? screen) => screen is null
        ? null
        : screen.Key is { } key ? key : screen.ByAccess;

    private static Access ActionAccessOf(AssistantActionRequirementKind kind) => kind switch
    {
        AssistantActionRequirementKind.Consumer => Access.Consumer,
        AssistantActionRequirementKind.Platform => Access.Platform,
        _ => Access.Business,
    };

    private static object[] ChannelsOf(CapabilityExposure exposure, Access? access) =>
        AllChannels.Select(channel =>
        {
            var on = exposure.Allows(channel, access);
            return (object)new
            {
                channel,
                on,
                reason = on ? null : exposure.ExclusionReason(channel, access) ?? DefaultOffReason(exposure.Kind, channel, access),
            };
        }).ToArray();

    private static string DefaultOffReason(CapabilityExposureKind kind, CapabilityChannel channel, Access? access) =>
        (kind, channel, access) switch
        {
            (CapabilityExposureKind.Person, CapabilityChannel.Mcp, _) =>
                "Dato o acción de cada persona: nunca se publica por credencial MCP.",
            (CapabilityExposureKind.Person, CapabilityChannel.WhatsApp, Access.Consumer) =>
                "El canal WhatsApp de empleados opera solo en acceso Empresa.",
            (CapabilityExposureKind.Platform, CapabilityChannel.WhatsApp or CapabilityChannel.Mcp, _) =>
                "Operación de Plataforma cerrada fuera de la web.",
            _ => "Canal no habilitado para esta exposición.",
        };
}

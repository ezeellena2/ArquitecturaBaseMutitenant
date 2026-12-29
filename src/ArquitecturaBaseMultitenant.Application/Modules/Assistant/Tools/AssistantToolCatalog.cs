using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// Las herramientas de lectura del turno: una por cada lectura de cada <see cref="IReadCapabilitySource"/> registrada (ADR 0074).
/// Discovery is filtered; it never replaces execution authorization.
/// </summary>
internal sealed class AssistantToolCatalog(IEnumerable<IReadCapabilitySource> sources, CapabilityInvoker invoker)
{
    private readonly IReadOnlyList<AssistantCapabilityTool> _versions =
        [.. sources.SelectMany(source => source.Capabilities.Select(capability => new AssistantCapabilityTool(capability, source, invoker)))];
    private IReadOnlyList<AssistantCapabilityTool> Current => invoker.LatestForChannel(_versions, tool => tool.Capability);

    /// <summary>Todas, sin filtrar por quien pregunta: para ejecutar una por su clave, que igual autoriza.</summary>
    internal IReadOnlyList<AssistantCapabilityTool> All => Current;
    internal AssistantCapabilityTool? Find(string key) => Current.SingleOrDefault(tool => tool.Key == key);
    internal AssistantCapabilityTool? Find(string key, int version) =>
        _versions.SingleOrDefault(tool => tool.Key == key && tool.Capability.Version == version);
    internal Task<IReadOnlyList<AssistantCapabilityTool>> ListAsync(CancellationToken ct) =>
        invoker.ListAvailableAsync(Current, tool => tool.Capability, ct);
}

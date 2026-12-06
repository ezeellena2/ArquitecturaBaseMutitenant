using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// Las herramientas de lectura del turno: una por cada lectura de cada <see cref="IReadCapabilitySource"/> registrada (ADR 0074).
/// Discovery is filtered; it never replaces execution authorization.
/// </summary>
internal sealed class AssistantToolCatalog(IEnumerable<IReadCapabilitySource> sources, CapabilityInvoker invoker, AssistantToolDataBuilder builder)
{
    private readonly IReadOnlyList<AssistantCapabilityTool> _tools =
        [.. sources.SelectMany(source => source.Capabilities.Select(capability => new AssistantCapabilityTool(capability, source, invoker, builder)))];
    /// <summary>Todas, sin filtrar por quien pregunta: para ejecutar una por su clave, que igual autoriza.</summary>
    internal IReadOnlyList<AssistantCapabilityTool> All => _tools;
    internal AssistantCapabilityTool? Find(string key) => _tools.SingleOrDefault(tool => tool.Key == key);
    internal async Task<IReadOnlyList<AssistantCapabilityTool>> ListAsync(CancellationToken ct)
    {
        var available = new List<AssistantCapabilityTool>();
        foreach (var tool in _tools)
            if (await tool.IsAvailableAsync(ct)) available.Add(tool);
        return available;
    }
}

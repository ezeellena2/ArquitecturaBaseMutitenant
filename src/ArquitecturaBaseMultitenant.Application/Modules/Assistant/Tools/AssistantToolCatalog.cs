using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;

/// <summary>
/// Las herramientas de lectura del turno: las de cada <see cref="IReadCapabilitySource"/> registrada y las que todavía no
/// migraron. Discovery is filtered; it never replaces execution authorization.
/// </summary>
internal sealed class AssistantToolCatalog(IEnumerable<IAssistantTool> tools, IEnumerable<IReadCapabilitySource> sources, CapabilityInvoker invoker)
{
    private readonly IReadOnlyList<IAssistantTool> _tools =
    [
        .. tools,
        .. sources.SelectMany(source => source.Capabilities.Select(capability => new AssistantCapabilityTool(capability, source, invoker))),
    ];
    internal IAssistantTool? Find(string key) => _tools.SingleOrDefault(tool => tool.Key == key);
    internal async Task<IReadOnlyList<IAssistantTool>> ListAsync(CancellationToken ct)
    {
        var available = new List<IAssistantTool>();
        foreach (var tool in _tools)
            if (await tool.IsAvailableAsync(ct)) available.Add(tool);
        return available;
    }
}

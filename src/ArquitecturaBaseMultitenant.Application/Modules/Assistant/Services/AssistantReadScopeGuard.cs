using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Vuelve a comprobar con cada área las filas y los totales que un permiso general no garantiza.</summary>
internal sealed class AssistantReadScopeGuard(IEnumerable<IPendingItemSource> pendingSources, Func<CapabilityInvoker> invoker,
    ICapabilityReadOnlyScope readOnly)
{
    internal async Task<bool> StillVisibleAsync(IReadOnlyCollection<AssistantReadRequirement> consulted, Guid id,
        Access current, CancellationToken ct)
    {
        // Solo la fuente del pendiente conoce la regla de cada tipo.
        foreach (var row in consulted.SelectMany(item => item.PendingItems).Distinct())
        {
            if (current != Access.Business) return false;
            var allowed = false;
            foreach (var source in pendingSources)
            {
                if (!await source.CanResolveAsync(row, id, ct)) continue;
                allowed = true;
                break;
            }
            if (!allowed) return false;
        }

        // El alcance de la herramienta ya se descartó. El invocador reautoriza y abre otro de solo lectura con el actor vigente.
        foreach (var item in consulted)
        {
            if (item.Recheck is not { } check) continue;
            var fresh = await invoker().InvokeAsync<CapabilityData>(check.Capability, check.Arguments,
                (parsed, token) => readOnly.RunAsync<IEnumerable<IReadCapabilitySource>, Result<CapabilityData>>(
                    (sources, inner) => check.ReloadAsync(sources, parsed, inner), token), ct);
            if (fresh.IsFailure || !check.Matches(fresh.Value)) return false;
        }
        return true;
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Capabilities;

/// <summary>
/// El que llama cuando ningún canal está instalado (sin el Asistente ni el MCP): nadie puede invocar nada. Así el núcleo del
/// catálogo se arma solo, y cada canal reemplaza este registro con el suyo.
/// </summary>
internal sealed class NoCapabilityCaller : ICapabilityCaller
{
    public Access? Access => null;

    public CapabilityChannel Channel => CapabilityChannel.Assistant;

    public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
        CancellationToken cancellationToken) => Task.FromResult<IReadOnlySet<Guid>?>(new HashSet<Guid>());
}

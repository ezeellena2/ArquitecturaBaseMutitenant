using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;

/// <summary>
/// Quién llama a una capacidad del catálogo (ADR 0074, enmienda del 2026-12-05): la persona del chat del Asistente o la
/// credencial del MCP. Es el único puerto de autorización de las lecturas y los reportes: ningún canal reescribe permisos,
/// módulos ni RLS. Lo usa solo <c>CapabilityInvoker</c>.
/// </summary>
public interface ICapabilityCaller
{
    /// <summary>El acceso de quien llama, o <c>null</c> si no tiene uno firmado.</summary>
    Access? Access { get; }

    /// <summary>El canal desde el que llama, que <c>CapabilityInvoker</c> aplica contra el <see cref="CapabilityExposure"/>.</summary>
    CapabilityChannel Channel => CapabilityChannel.Assistant;

    /// <summary>
    /// Si quien llama puede usar una capacidad con ese acceso, todos esos permisos y ese módulo prendido; con
    /// <paramref name="companyId"/>, los permisos se miden en esa empresa.
    /// </summary>
    Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId, CancellationToken cancellationToken);

    /// <summary>
    /// Empresas activas donde quien llama tiene todos los permisos de empresa pedidos, o <c>null</c> si los tiene a nivel de
    /// toda la organización o la capacidad no exige permisos de empresa.
    /// </summary>
    Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
        CancellationToken cancellationToken) => Task.FromResult<IReadOnlySet<Guid>?>(null);
}

/// <summary>Filtra un listado de empresa sin autorizar la ejecución de ninguna de sus capacidades.</summary>
internal interface IBusinessCapabilityCaller : ICapabilityCaller
{
    Task<IReadOnlySet<ReadCapability>> FilterBusinessAsync(IReadOnlyList<ReadCapability> candidates, CancellationToken ct);
}

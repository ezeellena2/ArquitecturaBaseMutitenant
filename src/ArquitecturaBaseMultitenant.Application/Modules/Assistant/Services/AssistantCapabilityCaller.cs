using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// La persona del chat como quien llama a una capacidad (ADR 0074): el acceso firmado, la puerta del Asistente, el aviso
/// vigente y los permisos efectivos de <see cref="AssistantAccessPolicy.CanExecuteAsync"/>, más el módulo de la capacidad prendido.
/// </summary>
internal sealed class AssistantCapabilityCaller(AssistantAccessPolicy policy, IFeatureService features) : ICapabilityCaller
{
    public Access? Access => policy.CurrentAccess;

    public async Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
        CancellationToken cancellationToken) =>
        await policy.CanExecuteAsync(access, permissions, companyId, cancellationToken)
        && (module is null || await features.IsEnabledAsync(module, cancellationToken));
}

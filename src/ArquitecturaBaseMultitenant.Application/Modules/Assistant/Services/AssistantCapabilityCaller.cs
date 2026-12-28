using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// La persona del chat como quien llama a una capacidad (ADR 0074): el acceso firmado, el canal del actor, la puerta del
/// Asistente, el aviso vigente y los permisos efectivos de <see cref="AssistantAccessPolicy.CanExecuteAsync"/>, más el módulo
/// de la capacidad prendido.
/// </summary>
internal sealed class AssistantCapabilityCaller(AssistantAccessPolicy policy, IFeatureService features,
    IExecutionActorContext? actors = null) : IBusinessCapabilityCaller
{
    public Access? Access => policy.CurrentAccess;

    public CapabilityChannel Channel => actors?.Actor?.Channel ?? CapabilityChannel.Assistant;

    public async Task<IReadOnlySet<ReadCapability>> FilterBusinessAsync(IReadOnlyList<ReadCapability> candidates,
        CancellationToken ct)
    {
        var available = new HashSet<ReadCapability>();
        var enabled = new HashSet<string>(StringComparer.Ordinal);
        foreach (var module in candidates.Select(item => item.Module).OfType<string>().Distinct(StringComparer.Ordinal))
            if (await features.IsEnabledAsync(module, ct)) enabled.Add(module);

        var granted = await policy.ForBusinessDiscoveryAsync(ct);
        if (granted is null) return available;
        foreach (var item in candidates)
            if ((item.Module is null || enabled.Contains(item.Module))
                && item.Permissions.All(permission => AssistantAccessPolicy.Holds(granted, permission))
                && (item.AnyOfPermissions is not { Count: > 0 } anyOf
                    || anyOf.Any(permission => AssistantAccessPolicy.Holds(granted, permission))))
                available.Add(item);
        return available;
    }

    public async Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
        CancellationToken cancellationToken) =>
        await policy.CanExecuteAsync(access, permissions, companyId, cancellationToken)
        && (module is null || await features.IsEnabledAsync(module, cancellationToken));

    public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
        CancellationToken cancellationToken) =>
        policy.PermittedCompanyIdsAsync(access, permissions, module, cancellationToken);
}

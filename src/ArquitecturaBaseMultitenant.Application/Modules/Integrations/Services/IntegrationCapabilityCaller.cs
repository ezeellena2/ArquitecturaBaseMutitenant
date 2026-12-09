using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Autoriza capacidades MCP con los roles vigentes, en la organización y empresa de la credencial.</summary>
public sealed class IntegrationCapabilityCaller(ICurrentUser currentUser, IPermissionService permissionService, ICompanyReader companies,
    IFeatureService features) : ICapabilityCaller
{
    public Access? Access => currentUser.IntegrationCredentialId is not null ? currentUser.Access : null;

    public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
        CancellationToken cancellationToken) => CanInvokeAsync(access, permissions, module, companyId, false, cancellationToken);

    /// <summary>Una lectura que exige empresa se puede descubrir con el permiso de alguna empresa activa.</summary>
    public ICapabilityCaller ForRequiredCompany() => new RequiredCompany(this);

    private async Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
        bool requiredCompany, CancellationToken ct)
    {
        if (currentUser.IntegrationCredentialId is not { } credentialId || Access != Domain.Users.Access.Business
            || access is not (null or Domain.Users.Access.Business)
            || !await features.IsEnabledAsync(IntegrationsFeature.Key, ct)
            || (module is not null && !await features.IsEnabledAsync(module, ct))) return false;

        var granted = await permissionService.GetIntegrationPermissionsAsync(credentialId, ct);
        if (granted.TenantId is null) return false;
        bool HasAll(IReadOnlyList<string> place) => permissions.All(permission => place.Contains(permission, StringComparer.Ordinal));

        if (companyId is { } company)
            return granted.ByCompany.TryGetValue(company, out var own) ? HasAll(own)
                : HasAll(granted.Assigned) && await companies.IsActiveAsync(company, ct);
        return HasAll(granted.Assigned) || (requiredCompany && granted.ByCompany.Values.Any(HasAll));
    }

    private sealed class RequiredCompany(IntegrationCapabilityCaller caller) : ICapabilityCaller
    {
        public Access? Access => caller.Access;

        public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
            CancellationToken cancellationToken) => caller.CanInvokeAsync(access, permissions, module, companyId, true, cancellationToken);
    }
}

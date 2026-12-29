using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Autoriza capacidades MCP con los roles vigentes, en la organización y empresa de la credencial.</summary>
public sealed class IntegrationCapabilityCaller(ICurrentUser currentUser, IPermissionService permissionService, ICompanyReader companies,
    IFeatureService features) : ICapabilityCaller
{
    public Access? Access => currentUser.IntegrationCredentialId is not null ? currentUser.Access : null;

    public CapabilityChannel Channel => CapabilityChannel.Mcp;

    public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
        CancellationToken cancellationToken) => CanInvokeAsync(access, permissions, module, companyId, false, null, cancellationToken);

    public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
        CancellationToken cancellationToken) => PermittedCompanyIdsAsync(access, permissions, module, null, cancellationToken);

    /// <summary>Una lectura que exige empresa se puede descubrir con el permiso de alguna empresa activa.</summary>
    public ICapabilityCaller ForRequiredCompany() => new CompanyAwareCaller(this, true, null);

    /// <summary>Proyecta una sola vez para un listado. Sus vistas se usan únicamente para decidir qué herramientas mostrar.</summary>
    public async Task<Discovery?> ForDiscoveryAsync(CancellationToken ct)
    {
        if (currentUser.IntegrationCredentialId is not { } credentialId || Access != Domain.Users.Access.Business
            || !await features.IsEnabledAsync(IntegrationsFeature.Key, ct)) return null;

        return await ForDiscoveryAsync(credentialId, ct);
    }

    // La pantalla ya verificó integrations.manage y el ámbito. Estas vistas solo se usan para descubrir.
    internal async Task<Discovery?> ForDiscoveryAsync(Guid credentialId, CancellationToken ct)
    {
        var granted = await permissionService.GetIntegrationPermissionsAsync(credentialId, ct);
        return granted.TenantId is null ? null : new Discovery(this, granted);
    }

    private async Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
        bool requiredCompany, BusinessPermissions? listed, CancellationToken ct)
    {
        if (currentUser.Access != Domain.Users.Access.Business
            || access is not (null or Domain.Users.Access.Business)
            || (module is not null && !await features.IsEnabledAsync(module, ct))) return false;

        var granted = listed ?? await CurrentGrantsAsync(ct);
        if (granted?.TenantId is null) return false;
        bool HasAll(IReadOnlyList<string> place) => permissions.All(permission => place.Contains(permission, StringComparer.Ordinal));

        if (companyId is { } company)
            return granted.ByCompany.TryGetValue(company, out var own) ? HasAll(own)
                : HasAll(granted.Assigned) && await companies.IsActiveAsync(company, ct);
        return HasAll(granted.Assigned) || (requiredCompany && granted.ByCompany.Values.Any(HasAll));
    }

    private async Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
        BusinessPermissions? listed, CancellationToken ct)
    {
        if (currentUser.Access != Domain.Users.Access.Business
            || access is not (null or Domain.Users.Access.Business)
            || (module is not null && !await features.IsEnabledAsync(module, ct))) return new HashSet<Guid>();

        var granted = listed ?? await CurrentGrantsAsync(ct);
        return granted?.TenantId is null ? new HashSet<Guid>() : granted.PermittedCompanyIds(permissions);
    }

    private async Task<BusinessPermissions?> CurrentGrantsAsync(CancellationToken ct) =>
        currentUser.IntegrationCredentialId is { } id && await features.IsEnabledAsync(IntegrationsFeature.Key, ct)
            ? await permissionService.GetIntegrationPermissionsAsync(id, ct) : null;

    public sealed class Discovery
    {
        internal Discovery(IntegrationCapabilityCaller caller, BusinessPermissions granted)
        {
            Grants = granted;
            Organization = new CompanyAwareCaller(caller, false, granted);
            RequiredCompany = new CompanyAwareCaller(caller, true, granted);
        }

        private BusinessPermissions Grants { get; }

        internal bool StillMatches(Discovery? current) =>
            current is not null && Grants.TenantId == current.Grants.TenantId
            && Grants.Assigned.ToHashSet(StringComparer.Ordinal).SetEquals(current.Grants.Assigned)
            && Grants.ByCompany.Count == current.Grants.ByCompany.Count
            && Grants.ByCompany.All(pair => current.Grants.ByCompany.TryGetValue(pair.Key, out var permissions)
                && pair.Value.ToHashSet(StringComparer.Ordinal).SetEquals(permissions));

        public ICapabilityCaller Organization { get; }
        public ICapabilityCaller RequiredCompany { get; }
    }

    private sealed class CompanyAwareCaller(IntegrationCapabilityCaller caller, bool requiredCompany, BusinessPermissions? listed)
        : ICapabilityCaller
    {
        public Access? Access => listed is null ? caller.Access : Domain.Users.Access.Business;

        public CapabilityChannel Channel => CapabilityChannel.Mcp;

        public Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId,
            CancellationToken cancellationToken) => caller.CanInvokeAsync(access, permissions, module, companyId,
                requiredCompany, listed, cancellationToken);

        public Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions, string? module,
            CancellationToken cancellationToken) => caller.PermittedCompanyIdsAsync(access, permissions, module, listed, cancellationToken);
    }
}

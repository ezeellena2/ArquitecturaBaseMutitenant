using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Rechecks the current actor, live gate and effective permissions on every internal execution.</summary>
internal sealed class AssistantAccessPolicy(ICurrentUser user, AssistantSessionPolicy session, IFeatureService features,
    IPermissionService organization, IPlatformPermissionService platform, IAssistantNoticeReader notices,
    IRequestCacheGenerations? generations = null, IEnumerable<IPendingItemSource>? pendingSources = null)
{
    internal Access? CurrentAccess => user.Access;

    // Los controles anidados comparten la lectura de generaciones sólo durante esta autorización.
    internal IDisposable? BeginAuthorization(Guid owner) =>
        generations?.BeginAuthorization(owner, session.BusinessTenantId);

    // Aceptar el primer aviso requiere CanUseAsync. Sólo la vía de datos/ejecución exige consentimiento vigente.
    internal async Task<bool> CanExecuteAsync(Access? access, IReadOnlyList<string> permissions,
        Guid? companyId, CancellationToken ct, string? module = null)
    {
        if (!await CanUseAsync(access, permissions, companyId, ct) || user.UserId is not { } owner) return false;
        if (module is not null && !await features.IsEnabledAsync(module, ct)) return false;
        return await AcceptedAsync(owner, ct);
    }

    private async Task<bool> AcceptedAsync(Guid owner, CancellationToken ct)
    {
        var version = notices.CurrentVersion;
        return await notices.ExistsAsync(owner, version, ct)
            && string.Equals(version, notices.CurrentVersion, StringComparison.Ordinal);
    }

    internal async Task<bool> CanUseAsync(Access? access, IReadOnlyList<string> permissions,
        Guid? companyId, CancellationToken ct)
    {
        if (user.UserId is not { } id || user.Access is not { } current || access is { } requested && requested != current)
            return false;
        using var decision = BeginAuthorization(id);
        if (!await ActiveAsync(ct)) return false;
        if (current == Access.Business) return await CanUseInBusinessAsync(id, permissions, companyId, ct);
        if (current == Access.Platform && !await platform.HasPermissionAsync(id, PlatformPermissions.Assistant.Use, ct)) return false;
        // En Personal ningún permiso de herramienta alcanza; en Plataforma, cada uno se pregunta a sus permisos.
        foreach (var permission in permissions)
            if (current != Access.Platform || !await platform.HasPermissionAsync(id, permission, ct)) return false;
        return true;
    }

    private async Task<bool> ActiveAsync(CancellationToken ct) =>
        await session.IsActiveAsync(ct) && await features.IsEnabledAsync("assistant", ct);

    // La proyección vive sólo durante el armado de una lista. No se retiene en el servicio ni se usa para ejecutar.
    internal async Task<BusinessPermissions?> ForBusinessDiscoveryAsync(CancellationToken ct)
    {
        if (user.UserId is not { } id || user.Access != Access.Business || session.BusinessTenantId is not { } tenantId)
            return null;
        using var decision = BeginAuthorization(id);
        if (!await ActiveAsync(ct)) return null;
        var granted = await organization.GetBusinessPermissionsAsync(id, ct);
        return granted.TenantId == tenantId && HasGate(granted) && await AcceptedAsync(id, ct)
            && user.UserId == id && user.Access == Access.Business && session.BusinessTenantId == tenantId ? granted : null;
    }

    internal async Task<IReadOnlySet<Guid>?> PermittedCompanyIdsAsync(Access? access, IReadOnlyList<string> permissions,
        string? module, CancellationToken ct)
    {
        if (user.UserId is not { } id || user.Access is not { } current || (access is { } requested && requested != current))
            return new HashSet<Guid>();
        using var decision = BeginAuthorization(id);
        if (!await ActiveAsync(ct) || (module is not null && !await features.IsEnabledAsync(module, ct))
            || !await AcceptedAsync(id, ct))
            return new HashSet<Guid>();
        if (current != Access.Business) return null;
        var granted = await organization.GetBusinessPermissionsAsync(id, ct);
        return HasGate(granted) ? granted.PermittedCompanyIds(permissions) : new HashSet<Guid>();
    }

    /// <summary>
    /// Si quien pregunta sigue pudiendo ver todo lo que la respuesta ya consultó, con las reglas de <c>CapabilityInvoker</c>: sus
    /// permisos, su módulo prendido y las empresas de donde salió. Lee los permisos una sola vez para toda la lista, porque se mira en
    /// cada guardado de texto. La sesión, el aviso y el uso del Asistente los comprueba antes quien llama.
    /// </summary>
    internal async Task<bool> StillMeetsAsync(IReadOnlyCollection<AssistantReadRequirement> consulted, CancellationToken ct)
    {
        if (user.UserId is not { } id || user.Access is not { } current) return false;
        using var decision = BeginAuthorization(id);
        foreach (var module in consulted.Select(item => item.Module).OfType<string>().Distinct(StringComparer.Ordinal))
            if (!await features.IsEnabledAsync(module, ct)) return false;
        // Los pendientes mezclan permisos de organización, empresa y módulo. Solo su fuente conoce la regla de cada tipo.
        foreach (var row in consulted.SelectMany(item => item.PendingItems).Distinct())
        {
            if (current != Access.Business || pendingSources is null) return false;
            var allowed = false;
            foreach (var source in pendingSources)
            {
                if (!await source.CanResolveAsync(row, id, ct)) continue;
                allowed = true;
                break;
            }
            if (!allowed) return false;
        }
        if (current == Access.Business)
        {
            var granted = await organization.GetBusinessPermissionsAsync(id, ct);
            return consulted.All(item => item.IsMet(permission => HoldsIn(granted, permission, item.CompanyIds)));
        }
        var held = current == Access.Platform ? await platform.GetPermissionsAsync(id, ct) : [];
        return consulted.All(item => item.IsMet(permission => held.Contains(permission, StringComparer.Ordinal)));
    }

    // Un permiso de empresa tiene que valer en todas las empresas de donde salió lo consultado, nunca «en alguna». Quien lo tiene en
    // toda la organización las cubre; si lo consultado sumó toda la organización, solo alcanza eso.
    private static bool HoldsIn(BusinessPermissions granted, string permission, IReadOnlySet<Guid>? companyIds) =>
        !Permissions.CompanyScoped.Contains(permission) ? Holds(granted, permission)
        : granted.PermittedCompanyIds([permission]) is not { } permitted
            || companyIds is not null && permitted.Count > 0 && companyIds.IsSubsetOf(permitted);

    private static bool HasGate(BusinessPermissions granted) =>
        granted.Organization.Contains(Permissions.Assistant.Use, StringComparer.Ordinal);

    internal static bool Holds(BusinessPermissions granted, string permission) =>
        granted.Organization.Contains(permission, StringComparer.Ordinal)
        || (permission.StartsWith("company.", StringComparison.Ordinal)
            && granted.ByCompany.Values.Any(values => values.Contains(permission, StringComparer.Ordinal)));

    // La puerta y cada permiso se comparan contra una sola lectura de cada proyección (base de la 12, permisos.md), con las
    // mismas respuestas que HasPermissionAsync y HasCompanyPermissionAsync.
    private async Task<bool> CanUseInBusinessAsync(Guid id, IReadOnlyList<string> permissions, Guid? companyId,
        CancellationToken ct)
    {
        var granted = await organization.GetBusinessPermissionsAsync(id, ct);
        if (!HasGate(granted)) return false;
        foreach (var permission in permissions)
        {
            var allowed = companyId is { } company && permission.StartsWith("company.", StringComparison.Ordinal)
                ? await organization.HasCompanyPermissionAsync(granted, company, permission, ct)
                : Holds(granted, permission);
            if (!allowed) return false;
        }
        return true;
    }
}

using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

/// <summary>Los espacios con un módulo vigente, para que un trabajo los descubra sin entrar a ninguno.</summary>
internal static class TenantModuleExtensions
{
    /// <summary>
    /// La regla de <see cref="TenantFeatureRow.IsModuleEnabled"/> dentro de la consulta: con una fila por origen, alguna vigente; sin
    /// filas del módulo, su valor de entrada en el catálogo.
    /// </summary>
    public static IQueryable<Tenant> WithModule(this IQueryable<Tenant> tenants, ApplicationDbContext context, FeatureDefinition module,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(module);
        var (key, defaultEnabled) = (module.Key, module.DefaultEnabled);
        var grants = context.TenantFeatures.AsNoTracking().Where(grant => grant.FeatureKey == key);
        return tenants.Where(tenant =>
            grants.Any(grant => grant.TenantId == tenant.Id && grant.Enabled && (grant.ExpiresAtUtc == null || nowUtc < grant.ExpiresAtUtc))
            || (defaultEnabled && !grants.Any(grant => grant.TenantId == tenant.Id)));
    }
}

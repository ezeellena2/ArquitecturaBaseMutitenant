using System.Globalization;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>Claves de HybridCache separadas por alcance; ninguna lectura arma el prefijo por su cuenta.</summary>
internal static class CacheKeys
{
    public static string Tenant(Guid tenantId, string resource) => Scoped("t", tenantId, resource);

    public static string Brand(Guid tenantId) => Tenant(tenantId, "brand");

    public static string PublicSite(Guid businessTenantId, string resource) => Scoped("s", businessTenantId, resource);

    public static string PublicSiteSlug(string normalizedSlug)
    {
        ValidateResource(normalizedSlug);
        return "s:" + normalizedSlug;
    }

    public static string User(Guid userId, string resource) => Scoped("u", userId, resource);

    public static string Platform(string resource)
    {
        ValidateResource(resource);
        return "p:" + resource;
    }

    // Inventario cerrado de valores que pueden esperar al vencimiento si se pierde la invalidación.
    // Usamos la misma lista para decidir la lectura y para borrar las claves al confirmar.
    private static readonly string[] References =
    [
        Platform("ref:currencies"), Platform("ref:countries"), Platform("ref:time-zones"),
        Platform("ref:cultures"), Platform("ref:tax-id-types"),
    ];
    private static readonly string[] Branding = [Platform("branding")];

    internal static string[] InvalidatedBy(string tag)
    {
        if (tag == CacheTags.PlatformConfiguration) return Branding;
        if (tag == CacheTags.References) return References;
        return tag.StartsWith("t:", StringComparison.Ordinal) && tag.EndsWith(":settings", StringComparison.Ordinal)
            ? [tag] : [];
    }

    private static string Scoped(string prefix, Guid scopeId, string resource)
    {
        if (scopeId == Guid.Empty)
        {
            throw new ArgumentException("A cache scope requires a non-empty ID.", nameof(scopeId));
        }

        ValidateResource(resource);
        return prefix + ":" + scopeId.ToString("N", CultureInfo.InvariantCulture) + ":" + resource;
    }

    private static void ValidateResource(string resource)
    {
        if (string.IsNullOrWhiteSpace(resource))
        {
            throw new ArgumentException("A cache key requires a resource.", nameof(resource));
        }
    }
}

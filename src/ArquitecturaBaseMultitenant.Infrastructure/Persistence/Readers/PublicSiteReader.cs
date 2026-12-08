using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// Resuelve el sitio público activo por subdominio usando la caché compartida (<c>s:&lt;slug&gt;</c>, 5 min, KAN-470) y
/// guardando únicamente subdominios existentes (<c>CacheNull: false</c>) para que consultas a subdominios aleatorios nunca
/// escriban entradas en Redis.
/// </summary>
internal sealed class PublicSiteReader(SharedCache cache) : IPublicSiteReader
{
    private static readonly TimeSpan Expiration = TimeSpan.FromMinutes(5);

    public Task<PublicSiteRow?> FindBySlugAsync(string normalizedSlug, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedSlug);
        var entry = new CacheEntry(
            CacheKeys.PublicSiteSlug(normalizedSlug),
            [CacheTags.PublicSites],
            Expiration,
            CacheNull: false);
        return cache.GetOrLoadAsync(
            entry,
            normalizedSlug,
            static (services, slug, ct) => LoadBySlugAsync(services.GetRequiredService<ApplicationDbContext>(), slug, ct),
            cancellationToken);
    }

    private static Task<PublicSiteRow?> LoadBySlugAsync(
        ApplicationDbContext context,
        string normalizedSlug,
        CancellationToken cancellationToken) =>
        (from page in context.PublicPages.AsNoTracking()
         join tenant in context.Tenants.AsNoTracking() on page.BusinessTenantId equals tenant.Id
         where tenant.Slug == normalizedSlug
             && tenant.Kind == TenantKind.Business
             && tenant.Status == TenantStatus.Active
             && page.IsPublished
             && page.PublishBlockedAtUtc == null
             && !context.Set<ReservedTenantSlug>().Any(reserved => reserved.Slug == normalizedSlug)
         select new PublicSiteRow(tenant.Id, tenant.Slug!))
        .SingleOrDefaultAsync(cancellationToken);
}

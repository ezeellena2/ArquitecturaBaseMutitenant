using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.PublicSite;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Solo el resumen sin autoría va a Redis. El editor lee una instantánea y resuelve los nombres vigentes.</summary>
internal sealed class OrganizationBrandReader(ApplicationDbContext context, ITenantContext tenant, SharedCache cache,
    UserDisplayNameReader people, IEnumerable<IIntegrationAuditActorReader> actors) : IOrganizationBrandReader
{
    public Task<OrganizationBrandSummaryRow?> FindCurrentAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequiredTenantId;
        return cache.GetOrLoadAsync(
            new CacheEntry(CacheKeys.Brand(tenantId), [CacheTags.Brand(tenantId)], TimeSpan.FromMinutes(5)),
            tenantId,
            static (services, id, ct) => services.GetRequiredService<OrganizationBrandLoader>().FindAsync(id, ct),
            cancellationToken);
    }

    public async Task<OrganizationBrandRow?> FindDetailAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequiredTenantId;
        var unnamed = AuditTexts.Actor(AuditActorKind.User);
        var result = await context.OrganizationBrands.AsNoTracking()
            .Where(brand => brand.TenantId == tenantId)
            .Select(brand => new
            {
                brand.Version,
                brand.Font,
                Colors = new OrganizationBrandColorsResponse(brand.Primary, brand.Menu, brand.MenuAccent,
                    brand.TopBar, brand.Header, brand.AlternateRow),
                History = context.OrganizationBrandRevisions.AsNoTracking()
                    .Where(row => row.TenantId == tenantId && row.BrandId == brand.Id)
                    .OrderByDescending(row => row.Number).Take(OrganizationBrandResponse.MaxRevisions)
                    .Select(row => new
                    {
                        row.Number,
                        row.Font,
                        row.SavedAtUtc,
                        row.SavedByUserId,
                        row.SavedByIntegrationCredentialId,
                        Colors = new OrganizationBrandColorsResponse(row.Primary, row.Menu, row.MenuAccent,
                            row.TopBar, row.Header, row.AlternateRow),
                    }).ToArray(),
            }).SingleOrDefaultAsync(cancellationToken);
        if (result is null) return null;

        var userIds = result.History.Select(row => row.SavedByUserId).OfType<Guid>().Distinct().ToArray();
        Dictionary<Guid, string> authors = userIds.Length == 0
            ? [] : await people.FindAuthorsAsync(userIds, unnamed, cancellationToken);
        var programs = result.History.Select(row => row.SavedByIntegrationCredentialId)
            .OfType<Guid>().Distinct().ToArray();
        var names = new Dictionary<Guid, string>();
        if (programs.Length > 0)
            foreach (var reader in actors)
                foreach (var (id, name) in await reader.NamesAsync(programs, cancellationToken))
                    names[id] = name;

        var integration = AuditTexts.Actor(AuditActorKind.Integration, null);
        var revisions = result.History.Select(row =>
        {
            var author = AuditTexts.Actor(AuditActorKind.System);
            if (row.SavedByUserId is { } userId)
                author = authors.GetValueOrDefault(userId, FormattingTexts.DeletedAccount);
            else if (row.SavedByIntegrationCredentialId is { } credential)
                author = names.TryGetValue(credential, out var name) ? $"{integration} · {name}" : integration;
            return new OrganizationBrandRevisionResponse(row.Number, row.Colors, row.Font, row.SavedAtUtc, author);
        }).ToArray();
        return new OrganizationBrandRow(result.Version, result.Colors, result.Font, revisions,
            result.History.Length == 0 ? null : result.History[0].SavedByUserId);
    }

    public async Task<IReadOnlyList<OrganizationBrandImageRow>> ListImagesAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequiredTenantId;
        var rows = await context.OrganizationBrandImages.AsNoTracking().Where(row => row.TenantId == tenantId)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => new OrganizationBrandImageRow(row.Id, row.Kind, row.Version,
            BrandImageResponse.Of(row.Current), BrandImageResponse.Of(row.Previous)))];
    }

    public Task<LegacyLogoRow?> FindLegacyLogoAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequiredTenantId;
        return LegacyLogos(context, tenantId)
            .Select(page => new LegacyLogoRow(page.Id, new BrandImageContent(page.LogoBytes!, page.LogoContentType!)))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>La página con un logo propio, mientras la organización no haya guardado uno en Marca.</summary>
    internal static IQueryable<PublicPage> LegacyLogos(ApplicationDbContext context, Guid tenantId) =>
        context.PublicPages.AsNoTracking().Where(page => page.BusinessTenantId == tenantId
            && page.LogoBytes != null && page.LogoContentType != null
            && !context.OrganizationBrandImages.Any(image => image.TenantId == tenantId && image.Kind == BrandImageKind.Logo));
}

/// <summary>Lee una marca confirmada desde un ámbito aislado. Con los valores originales la sesión recibe null.</summary>
internal sealed class OrganizationBrandLoader(ApplicationDbContext context, ITenantScope tenantScope)
{
    public async Task<OrganizationBrandSummaryRow?> FindAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = tenantScope.Enter(tenantId);
        var brand = await context.OrganizationBrands.AsNoTracking()
            .Where(brand => brand.TenantId == tenantId && (brand.Font != BrandFont.InterKey
                || brand.Primary != null || brand.Menu != null || brand.MenuAccent != null
                || brand.TopBar != null || brand.Header != null || brand.AlternateRow != null))
            .Select(brand => new OrganizationBrandSummaryRow(brand.Version, new OrganizationBrandColorsResponse(
                brand.Primary, brand.Menu, brand.MenuAccent, brand.TopBar, brand.Header, brand.AlternateRow), brand.Font))
            .SingleOrDefaultAsync(cancellationToken);
        var images = await context.OrganizationBrandImages.AsNoTracking().Where(image => image.TenantId == tenantId)
            .ToListAsync(cancellationToken);
        var logo = BrandImageResponse.Of(images.SingleOrDefault(image => image.Kind == BrandImageKind.Logo)?.Current)
            ?? await OrganizationBrandReader.LegacyLogos(context, tenantId)
                .Select(page => new BrandImageResponse(page.Id, null, null, BrandImageTone.Neutral)).SingleOrDefaultAsync(cancellationToken);
        var icon = BrandImageResponse.Of(images.SingleOrDefault(image => image.Kind == BrandImageKind.Icon)?.Current);
        if (logo is null && icon is null) return brand;
        brand ??= new OrganizationBrandSummaryRow(0, new(null, null, null, null, null, null), BrandFont.InterKey);
        return brand with { Logo = logo, Icon = icon };
    }
}

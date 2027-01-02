using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Actualiza la marca y su historial bajo la misma versión y transacción de la organización activa.</summary>
internal sealed class OrganizationBrandRepository(ApplicationDbContext context, ITenantContext tenant)
    : IOrganizationBrandRepository
{
    public async Task<OrganizationBrand?> GetCurrentAsync(uint expectedVersion, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var brand = await context.OrganizationBrands.SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);
        if (brand is not null)
            context.Entry(brand).Property(row => row.Version).OriginalValue = expectedVersion;
        return brand;
    }

    public void Add(OrganizationBrand brand)
    {
        ArgumentNullException.ThrowIfNull(brand);
        context.RequireTransaction();
        _ = tenant.RequiredTenantId;
        context.OrganizationBrands.Add(brand);
    }

    public async Task SaveRevisionAsync(OrganizationBrand brand, Guid? userId, Guid? integrationCredentialId,
        DateTime atUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(brand);
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var history = context.OrganizationBrandRevisions;
        var recent = await history.Where(row => row.TenantId == tenantId && row.BrandId == brand.Id)
            .OrderByDescending(row => row.Number).Take(OrganizationBrandResponse.MaxRevisions)
            .ToArrayAsync(cancellationToken);

        // El número siempre avanza: una propuesta que apuntaba a la revisión reemplazada no puede usar la nueva.
        var last = recent.Length == 0 ? null : recent[0];
        if (last?.IsFromSameIntegration(integrationCredentialId) == true)
            history.Remove(last);
        else if (recent.Length == OrganizationBrandResponse.MaxRevisions)
            history.Remove(recent[^1]);

        history.Add(OrganizationBrandRevision.Seal(brand, (last?.Number ?? 0) + 1, userId, integrationCredentialId, atUtc));
    }

    public async Task<Guid?> LockLogoAsync(CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenantId, "organization-brand", "images")], cancellationToken);
        return await context.OrganizationBrandImages.Where(row => row.TenantId == tenantId && row.Kind == BrandImageKind.Logo)
            .Select(row => row.CurrentFileId).SingleOrDefaultAsync(cancellationToken);
    }

    public Task<OrganizationBrandImage?> GetImageAsync(BrandImageKind kind, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.OrganizationBrandImages.SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Kind == kind, cancellationToken);
    }

    public void Add(OrganizationBrandImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        context.RequireTransaction();
        _ = tenant.RequiredTenantId;
        context.OrganizationBrandImages.Add(image);
    }
}

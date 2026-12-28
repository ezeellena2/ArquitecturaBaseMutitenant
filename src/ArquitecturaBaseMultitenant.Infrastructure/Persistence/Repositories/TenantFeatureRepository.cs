using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Modifica habilitaciones dentro del único límite del servicio.</summary>
internal sealed class TenantFeatureRepository(ApplicationDbContext context) : ITenantFeatureRepository
{
    public Task LockAsync(Guid tenantId, string key, CancellationToken cancellationToken) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.TenantFeature(tenantId, key)], cancellationToken);

    public Task LockForChangeAsync(Guid tenantId, string key, CancellationToken cancellationToken) =>
        context.AcquireAdvisoryLocksAsync(
            [AdvisoryLockKeys.TenantState(tenantId), AdvisoryLockKeys.TenantFeature(tenantId, key)], cancellationToken);

    public async Task<IReadOnlyList<TenantFeature>> ListForUpdateAsync(Guid tenantId, string key, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        return await context.TenantFeatures.Where(row => row.TenantId == tenantId && row.FeatureKey == key)
            .OrderByDescending(row => row.ModifiedAtUtc ?? row.CreatedAtUtc).ThenBy(row => row.Source)
            .ToArrayAsync(cancellationToken);
    }

    public void Add(TenantFeature feature)
    {
        context.RequireTransaction();
        context.TenantFeatures.Add(feature);
    }

    public void MarkUpdated(TenantFeature feature, uint? expectedVersion = null)
    {
        context.RequireTransaction();
        var entry = context.Entry(feature);
        if (expectedVersion is { } version) entry.Property(row => row.Version).OriginalValue = version;
        entry.State = EntityState.Modified;
    }
}

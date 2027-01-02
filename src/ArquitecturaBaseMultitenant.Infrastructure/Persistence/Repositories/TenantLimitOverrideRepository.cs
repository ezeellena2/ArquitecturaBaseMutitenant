using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>El bloqueo del par organización y clave cubre alta, cambio y retiro de la misma excepción.</summary>
internal sealed class TenantLimitOverrideRepository(ApplicationDbContext context) : ITenantLimitOverrideRepository
{
    public async Task<TenantLimitOverride?> FindForUpdateAsync(Guid tenantId, string key, CancellationToken ct)
    {
        context.RequireTransaction();
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.TenantState(tenantId),
            AdvisoryLockKeys.For(tenantId, "module-limit", key)], ct);
        return await context.Set<TenantLimitOverride>().SingleOrDefaultAsync(row => row.TenantId == tenantId && row.LimitKey == key, ct);
    }

    public void Add(TenantLimitOverride row)
    {
        context.RequireTransaction();
        context.Set<TenantLimitOverride>().Add(row);
    }

    public void MarkUpdated(TenantLimitOverride row, uint version)
    {
        context.RequireTransaction();
        var entry = context.Entry(row);
        entry.Property(x => x.Version).OriginalValue = version;
        entry.Property(x => x.Reason).IsModified = true;
    }

    public void Remove(TenantLimitOverride row, uint version)
    {
        context.RequireTransaction();
        context.Entry(row).Property(x => x.Version).OriginalValue = version;
        context.Set<TenantLimitOverride>().Remove(row);
    }
}

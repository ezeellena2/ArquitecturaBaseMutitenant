using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormsAccountDeletionCleanupRepository(ApplicationDbContext db, ITenantContext tenant)
    : IFormsAccountDeletionCleanupRepository
{
    public void RequireTransaction() => db.RequireTransaction();

    public async Task<IReadOnlyList<FormRecord>> ListRespondentRecordsForUpdateAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenant.RequiredTenantId;
        var rows = await db.Set<FormRecord>().FromSqlInterpolated($"""
            SELECT * FROM tenant."FormRecords"
            WHERE "TenantId" = {tenantId} AND "RespondentUserId" = {userId}
            ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        foreach (var row in rows)
        {
            if (db.Entry(row).State == EntityState.Unchanged)
            {
                await db.Entry(row).ReloadAsync(ct);
            }
        }

        return rows;
    }

    public async Task<IReadOnlyList<FormWorkLease>> ListWorkLeasesAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<FormWorkLease>()
            .Where(lease => lease.TenantId == tenantId && lease.UserId == userId)
            .ToArrayAsync(ct);
    }

    public void RemoveWorkLeases(IEnumerable<FormWorkLease> leases) => db.RemoveRange(leases);

    public async Task<IReadOnlyList<FormDashboardSettings>> ListDashboardSettingsAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<FormDashboardSettings>()
            .Where(settings => settings.TenantId == tenantId && settings.UserId == userId)
            .ToArrayAsync(ct);
    }

    public void RemoveDashboardSettings(IEnumerable<FormDashboardSettings> settings) => db.RemoveRange(settings);
}

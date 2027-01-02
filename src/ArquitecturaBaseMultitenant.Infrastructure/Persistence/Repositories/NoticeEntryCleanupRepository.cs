using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Notifications;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Borra por período o vencimiento sin cargar el historial. La organización se obtiene del alcance de la transacción.</summary>
internal sealed class NoticeEntryCleanupRepository(ApplicationDbContext context, ITenantContext tenant, IMemberRepository members)
    : INoticeEntryCleanupRepository
{
    // Con RLS forzada, sin organización no se vería ninguna fila y el borrado terminaría sin avisar.
    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithExpiredAsync(DateTime throughUtc, CancellationToken ct) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_organizations_with_expired_notices({throughUtc}) AS id""").ToArrayAsync(ct);

    public async Task DeletePeriodAsync(Guid memberId, Guid periodId, CancellationToken ct)
    {
        context.RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfEqual(memberId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(periodId, Guid.Empty);
        var tenantId = tenant.RequiredTenantId;
        // También en la baja de cuenta, en el mismo orden que quien escribe una novedad.
        await members.LockAsync(memberId, ct);
        DiscardPending(periodId);
        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM tenant."NoticeEntries"
            WHERE "TenantId" = {tenantId} AND "MembershipPeriodId" = {periodId}
            """, ct);
    }

    // La salida puede compartir transacción con un productor. Ningún cambio seguido debe sobrevivir al borrado.
    internal void DiscardPending(Guid periodId)
    {
        var tenantId = tenant.RequiredTenantId;
        var tracked = context.ChangeTracker.Entries<NoticeEntry>()
            .Where(row => row.Entity.MembershipPeriodId == periodId && (row.Entity.TenantId == tenantId
                || (row.State == EntityState.Added && row.Entity.TenantId == Guid.Empty)))
            .ToArray();
        foreach (var row in tracked) row.State = EntityState.Detached;
    }

    public Task<int> DeleteExpiredAsync(DateTime throughUtc, int batchSize, CancellationToken ct)
    {
        context.RequireTransaction();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        if (throughUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(throughUtc));
        var tenantId = tenant.RequiredTenantId;
        return context.Database.ExecuteSqlAsync($"""
            DELETE FROM tenant."NoticeEntries"
            WHERE "TenantId" = {tenantId} AND "Id" IN (
                SELECT "Id" FROM tenant."NoticeEntries"
                WHERE "TenantId" = {tenantId} AND "ExpiresAtUtc" <= {throughUtc}
                ORDER BY "ExpiresAtUtc", "Id" LIMIT {batchSize})
            """, ct);
    }
}

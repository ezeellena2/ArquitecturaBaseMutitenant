using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Escribe y purga los vínculos de idempotencia durable dentro de la transacción activa (ADR 0077 §3, KAN-457).</summary>
internal sealed class DurableIdempotencyRepository(
    ApplicationDbContext context,
    ITenantContext tenantContext) : IDurableIdempotencyRepository
{
    public void Add(DurableIdempotencyBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        context.RequireTransaction();
        context.DurableIdempotencyBindings.Add(binding);
    }

    public void AddPlatform(PlatformDurableIdempotencyBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        context.RequireTransaction();
        context.PlatformDurableIdempotencyBindings.Add(binding);
    }

    public async Task<int> DeleteExpiredAsync(
        DateTime expiredBeforeUtc,
        int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        context.RequireTransaction();

        if (tenantContext.TenantId is { } tenantId)
        {
            return await context.Database.ExecuteSqlAsync($"""
                DELETE FROM tenant."DurableIdempotencyBindings"
                WHERE ("TenantId", "Id") IN (
                    SELECT "TenantId", "Id"
                    FROM tenant."DurableIdempotencyBindings"
                    WHERE "TenantId" = {tenantId} AND "CreatedAtUtc" <= {expiredBeforeUtc}
                    ORDER BY "CreatedAtUtc", "Id"
                    LIMIT {limit}
                    FOR UPDATE SKIP LOCKED)
                """, cancellationToken);
        }

        return await context.Database.ExecuteSqlAsync($"""
            DELETE FROM platform."PlatformDurableIdempotencyBindings"
            WHERE "Id" IN (
                SELECT "Id"
                FROM platform."PlatformDurableIdempotencyBindings"
                WHERE "CreatedAtUtc" <= {expiredBeforeUtc}
                ORDER BY "CreatedAtUtc", "Id"
                LIMIT {limit}
                FOR UPDATE SKIP LOCKED)
            """, cancellationToken);
    }

    public async Task RemoveByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        if (tenantContext.TenantId is { } tenantId)
        {
            await context.Database.ExecuteSqlAsync($"""
                DELETE FROM tenant."DurableIdempotencyBindings"
                WHERE "TenantId" = {tenantId} AND "OwnerUserId" = {ownerUserId}
                """, cancellationToken);
            return;
        }

        await context.Database.ExecuteSqlAsync($"""
            DELETE FROM platform."PlatformDurableIdempotencyBindings"
            WHERE "OwnerUserId" = {ownerUserId}
            """, cancellationToken);
    }
}

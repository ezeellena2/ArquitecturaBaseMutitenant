using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee los vínculos confirmados de idempotencia durable en el alcance activo (<c>tenant</c> o <c>platform</c>) y descubre organizaciones con filas vencidas (ADR 0077 §3, KAN-457).</summary>
internal sealed class DurableIdempotencyReader(
    ApplicationDbContext context,
    ITenantContext tenantContext) : IDurableIdempotencyReader
{
    public Task<DurableIdempotencyBindingRow?> FindByKeyAsync(
        Guid ownerUserId,
        Guid key,
        CancellationToken cancellationToken) =>
        tenantContext.TenantId is not null
            ? context.DurableIdempotencyBindings
                .AsNoTracking()
                .Where(row => row.OwnerUserId == ownerUserId && row.Key == key)
                .Select(row => new DurableIdempotencyBindingRow(
                    row.Id,
                    row.Kind,
                    row.Route,
                    row.BodyHash,
                    row.TargetId,
                    row.CreatedAtUtc))
                .SingleOrDefaultAsync(cancellationToken)
            : context.PlatformDurableIdempotencyBindings
                .AsNoTracking()
                .Where(row => row.OwnerUserId == ownerUserId && row.Key == key)
                .Select(row => new DurableIdempotencyBindingRow(
                    row.Id,
                    row.Kind,
                    row.Route,
                    row.BodyHash,
                    row.TargetId,
                    row.CreatedAtUtc))
                .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListTenantIdsWithExpiredAsync(
        DateTime expiredBeforeUtc,
        CancellationToken cancellationToken) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_tenants_with_expired_durable_idempotency_bindings({expiredBeforeUtc}) AS id""")
            .ToArrayAsync(cancellationToken);
}

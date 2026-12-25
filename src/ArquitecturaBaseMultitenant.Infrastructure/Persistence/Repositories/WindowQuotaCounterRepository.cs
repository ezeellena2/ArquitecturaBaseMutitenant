using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Serializa las reservas y devoluciones en la UoW del caso que las posee.</summary>
internal sealed class WindowQuotaCounterRepository(ApplicationDbContext database, ITenantContext tenant) : IWindowQuotaCounterRepository
{
    public async Task<IReadOnlyList<int>> LockAsync(IReadOnlyList<WindowQuotaBucket> buckets, DateTime nowUtc, CancellationToken ct)
    {
        database.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var counts = new int[buckets.Count];
        foreach (var index in Enumerable.Range(0, buckets.Count)
            .OrderBy(index => buckets[index].Key.Purpose)
            .ThenBy(index => buckets[index].Key.WindowKey, StringComparer.Ordinal)
            .ThenBy(index => buckets[index].Key.SubjectHash, StringComparer.Ordinal))
        {
            var bucket = buckets[index];
            var purpose = (int)bucket.Key.Purpose;
            var turn = AdvisoryLockKeys.For(tenantId, "window-quota",
                FormattableString.Invariant($"{purpose}:{bucket.Key.SubjectHash}"));
            var otherDays = WindowQuotaWindowResolver.OtherCivilDays(bucket.Key.WindowKey, nowUtc).ToArray();
            // Dos sentencias en un viaje. La primera toma el turno del sujeto, porque dos zonas escriben cubos distintos; la
            // segunda lee con una foto posterior a ese turno. Un cambio de zona puede mover el fin de la misma fecha civil y
            // nunca adelanta la limpieza de ese cubo.
            var returned = await database.Database.SqlQuery<int>($"""
                INSERT INTO tenant."WindowQuotaCounters" AS bucket ("TenantId", "Purpose", "WindowKey", "SubjectHash", "Count", "ExpiresAtUtc")
                SELECT {tenantId}, {purpose}, {bucket.Key.WindowKey}, {bucket.Key.SubjectHash}, 0, {bucket.ExpiresAtUtc}
                FROM (SELECT pg_advisory_xact_lock(hashtextextended({turn}, 0))) AS turn
                ON CONFLICT ("TenantId", "Purpose", "WindowKey", "SubjectHash") DO UPDATE
                    SET "ExpiresAtUtc" = GREATEST(bucket."ExpiresAtUtc", EXCLUDED."ExpiresAtUtc");
                SELECT LEAST(own."Count" + COALESCE((
                    SELECT sum(other."Count") FROM tenant."WindowQuotaCounters" AS other
                    WHERE other."TenantId" = {tenantId} AND other."Purpose" = {purpose} AND other."WindowKey" = ANY ({otherDays})
                        AND other."SubjectHash" = {bucket.Key.SubjectHash} AND other."ExpiresAtUtc" > {nowUtc}), 0), 2147483647)::integer AS "Value"
                FROM tenant."WindowQuotaCounters" AS own
                WHERE own."TenantId" = {tenantId} AND own."Purpose" = {purpose} AND own."WindowKey" = {bucket.Key.WindowKey}
                    AND own."SubjectHash" = {bucket.Key.SubjectHash}
                """).ToListAsync(ct);
            counts[index] = returned.Single();
        }

        return counts;
    }

    public Task IncrementAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, CancellationToken ct)
    {
        database.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var (purposes, windows, subjects) = ToColumns(keys);
        return database.Database.ExecuteSqlAsync($"""
            UPDATE tenant."WindowQuotaCounters" AS bucket SET "Count" = bucket."Count" + {amount}
            FROM unnest({purposes}, {windows}, {subjects}) AS k(purpose, window_key, subject_hash)
            WHERE bucket."TenantId" = {tenantId} AND bucket."Purpose" = k.purpose
                AND bucket."WindowKey" = k.window_key AND bucket."SubjectHash" = k.subject_hash
            """, ct);
    }

    public async Task ReleaseAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, DateTime nowUtc, CancellationToken ct)
    {
        database.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var (purposes, windows, subjects) = ToColumns(keys);
        // Usa el mismo orden ordinal que la reserva. Ignora las ventanas que ya salieron y nunca crea un cubo.
        var counts = await database.Database.SqlQuery<int>($"""
            SELECT bucket."Count" AS "Value" FROM tenant."WindowQuotaCounters" AS bucket
            JOIN unnest({purposes}, {windows}, {subjects}) AS k(purpose, window_key, subject_hash)
                ON bucket."Purpose" = k.purpose AND bucket."WindowKey" = k.window_key AND bucket."SubjectHash" = k.subject_hash
            WHERE bucket."TenantId" = {tenantId} AND bucket."ExpiresAtUtc" > {nowUtc}
            ORDER BY bucket."Purpose", bucket."WindowKey" COLLATE "C", bucket."SubjectHash" COLLATE "C"
            FOR UPDATE OF bucket
            """).ToListAsync(ct);
        if (counts.Any(count => count < amount))
            throw new InvalidOperationException("The quota is missing its reservation.");
        if (counts.Count == 0) return;

        await database.Database.ExecuteSqlAsync($"""
            UPDATE tenant."WindowQuotaCounters" AS bucket SET "Count" = bucket."Count" - {amount}
            FROM unnest({purposes}, {windows}, {subjects}) AS k(purpose, window_key, subject_hash)
            WHERE bucket."TenantId" = {tenantId} AND bucket."Purpose" = k.purpose
                AND bucket."WindowKey" = k.window_key AND bucket."SubjectHash" = k.subject_hash
                AND bucket."ExpiresAtUtc" > {nowUtc}
            """, ct);
    }

    public async Task<IReadOnlyList<Guid>> ListOrganizationsWithExpiredAsync(DateTime nowUtc, CancellationToken ct) =>
        await database.Database.SqlQuery<Guid>(
            $"SELECT tenant.list_organizations_with_expired_window_quotas({nowUtc}) AS \"Value\"").ToListAsync(ct);

    public Task<int> DeleteExpiredAsync(DateTime nowUtc, int batchSize, CancellationToken ct)
    {
        database.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return database.Database.ExecuteSqlAsync($"""
            WITH expired AS (
                SELECT "Purpose", "WindowKey", "SubjectHash" FROM tenant."WindowQuotaCounters"
                WHERE "TenantId" = {tenantId} AND "ExpiresAtUtc" <= {nowUtc}
                ORDER BY "ExpiresAtUtc", "Purpose", "WindowKey", "SubjectHash"
                LIMIT {batchSize} FOR UPDATE SKIP LOCKED
            )
            DELETE FROM tenant."WindowQuotaCounters" AS bucket USING expired
            WHERE bucket."TenantId" = {tenantId} AND bucket."Purpose" = expired."Purpose"
                AND bucket."WindowKey" = expired."WindowKey" AND bucket."SubjectHash" = expired."SubjectHash"
            """, ct);
    }

    private static (int[] Purposes, string[] Windows, string[] Subjects) ToColumns(IReadOnlyList<WindowQuotaKey> keys) =>
        ([.. keys.Select(key => (int)key.Purpose)], [.. keys.Select(key => key.WindowKey)], [.. keys.Select(key => key.SubjectHash)]);
}

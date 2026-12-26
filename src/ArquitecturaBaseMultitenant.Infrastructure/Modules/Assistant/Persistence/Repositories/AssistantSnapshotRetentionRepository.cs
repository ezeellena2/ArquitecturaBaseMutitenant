using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>Busca por su índice las respuestas vencidas y las vacía en la base sin traer su contenido.</summary>
internal sealed class AssistantSnapshotRetentionRepository(ApplicationDbContext db, ITenantContext tenant)
    : IAssistantSnapshotRetentionRepository
{
    public async Task<IReadOnlyList<AssistantSnapshotRetentionCandidate>> ListExpiredAsync(DateTime nowUtc, int limit, CancellationToken ct,
        AssistantSnapshotRetentionCandidate? after = null)
    {
        if (after is { IndexId: var indexId } && indexId == Guid.Empty)
            throw new ArgumentException("A cursor must come from the retention index projection.", nameof(after));
        var query = after is null ? db.Set<AssistantSnapshotRetentionIndex>().AsNoTracking()
            : db.Set<AssistantSnapshotRetentionIndex>().FromSqlInterpolated($"""
                SELECT * FROM platform."AssistantSnapshotRetentionIndices"
                WHERE ("ExpiresAtUtc", "Id") > ({after.ExpiresAtUtc}, {after.IndexId})
                """).AsNoTracking();
        return await query.Where(row => row.ExpiresAtUtc <= nowUtc)
            .OrderBy(row => row.ExpiresAtUtc).ThenBy(row => row.Id).Take(limit)
            .Select(row => new AssistantSnapshotRetentionCandidate(row.OperationId, row.ScopeTenantId)
            { IndexId = row.Id, ExpiresAtUtc = row.ExpiresAtUtc }).ToArrayAsync(ct);
    }

    public async Task<int> PurgeExpiredAsync(IReadOnlyCollection<Guid> operationIds, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        Guid[] requested = [.. operationIds];
        // Primero los índices y después el contenido, como todo lo que lo cambia.
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT "OperationId" AS "Value" FROM platform."AssistantSnapshotRetentionIndices"
            WHERE "OperationId" = ANY({requested}) AND "ScopeTenantId" IS NOT DISTINCT FROM {tenant.TenantId} AND "ExpiresAtUtc" <= {nowUtc}
            ORDER BY "OperationId" FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        if (ids.Length == 0) return 0;
        var createdBeforeUtc = AssistantSnapshotRetentionIndex.ContentCutoffUtc(nowUtc);
        var resolved = tenant.TenantId is { } tenantId
            ? await EmptyOrganizationAsync(tenantId, ids, createdBeforeUtc, nowUtc, ct)
            : await EmptyPlatformAsync(ids, createdBeforeUtc, ct);
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM platform."AssistantSnapshotRetentionIndices" WHERE "OperationId" = ANY({resolved})
            """, ct);
    }

    private async Task<Guid[]> EmptyOrganizationAsync(Guid tenantId, Guid[] ids, DateTime createdBeforeUtc, DateTime nowUtc, CancellationToken ct)
    {
        var emptied = await db.Database.SqlQuery<Guid>($$"""
            WITH locked AS MATERIALIZED (
                SELECT "Id" FROM tenant."AssistantDurableOperations"
                WHERE "TenantId" = {{tenantId}} AND "Id" = ANY({{ids}}) AND "CreatedAtUtc" <= {{createdBeforeUtc}}
                ORDER BY "Id" FOR UPDATE SKIP LOCKED)
            UPDATE tenant."AssistantDurableOperations" AS operation SET "SnapshotJson" = NULL, "QuickKey" = NULL, "SubjectUserIds" = '{}'
            FROM locked WHERE operation."TenantId" = {{tenantId}} AND operation."Id" = locked."Id" RETURNING operation."Id" AS "Value"
            """).ToArrayAsync(ct);
        var operations = await db.Set<AssistantDurableOperation>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && ids.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(ct);
        Guid[] others = [.. ids.Except(operations)];
        if (others.Length == 0) return emptied;
        // Sin permiso de edición, un documento no se puede saltear: si otro lo tiene, el borrado se rinde enseguida y revierte el lote.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SET LOCAL lock_timeout = '250ms';
            DELETE FROM tenant."AssistantDocumentWorkResults"
            WHERE "Id" = ANY({others}) AND "TenantId" = {tenantId} AND "ExpiresAtUtc" <= {nowUtc}
            """, ct);
        var current = await db.Set<AssistantDocumentWorkResult>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && others.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(ct);
        return [.. emptied, .. others.Except(current)];
    }

    private async Task<Guid[]> EmptyPlatformAsync(Guid[] ids, DateTime createdBeforeUtc, CancellationToken ct)
    {
        var emptied = await db.Database.SqlQuery<Guid>($$"""
            WITH locked AS MATERIALIZED (
                SELECT "Id" FROM platform."PlatformAssistantDurableOperations"
                WHERE "Id" = ANY({{ids}}) AND "CreatedAtUtc" <= {{createdBeforeUtc}} ORDER BY "Id" FOR UPDATE SKIP LOCKED)
            UPDATE platform."PlatformAssistantDurableOperations" AS operation SET "SnapshotJson" = NULL, "QuickKey" = NULL, "SubjectUserIds" = '{}'
            FROM locked WHERE operation."Id" = locked."Id" RETURNING operation."Id" AS "Value"
            """).ToArrayAsync(ct);
        var operations = await db.Set<PlatformAssistantDurableOperation>().AsNoTracking()
            .Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(ct);
        return [.. emptied, .. ids.Except(operations)];
    }

    public Task RemoveIndicesAsync(IReadOnlyList<Guid> operationIds, CancellationToken ct) =>
        AssistantSnapshotRetentionWriter.RemoveIndicesAsync(db, operationIds.ToArray(), ct);

    public void RemoveOperation(AssistantDurableOperationBase operation) => db.Remove(operation);

    public async Task<IReadOnlyList<AssistantDurableOperationBase>> LockAccountOperationsAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (tenant.TenantId is { } tenantId)
        {
            // The deletion processor already holds the target identity; taking shares on other owners would form cycles.
            var ids = await db.Set<AssistantDurableOperation>().AsNoTracking()
                .Where(row => row.TenantId == tenantId && (row.OwnerUserId == userId || row.SubjectUserIds.Contains(userId)))
                .Select(row => row.Id).ToArrayAsync(ct);
            await AssistantSnapshotRetentionWriter.LockIndicesAsync(db, ids, ct);
            var rows = await db.Set<AssistantDurableOperation>().FromSqlInterpolated($"""
                SELECT *, xmin FROM tenant."AssistantDurableOperations"
                WHERE "TenantId" = {tenantId} AND ("OwnerUserId" = {userId} OR "SubjectUserIds" @> ARRAY[{userId}]::uuid[])
                ORDER BY "Id" FOR UPDATE
                """).ToArrayAsync(ct);
            return rows;
        }
        else
        {
            var ids = await db.Set<PlatformAssistantDurableOperation>().AsNoTracking()
                .Where(row => row.OwnerUserId == userId || row.SubjectUserIds.Contains(userId)).Select(row => row.Id).ToArrayAsync(ct);
            await AssistantSnapshotRetentionWriter.LockIndicesAsync(db, ids, ct);
            var rows = await db.Set<PlatformAssistantDurableOperation>().FromSqlInterpolated($"""
                SELECT *, xmin FROM platform."PlatformAssistantDurableOperations"
                WHERE "OwnerUserId" = {userId} OR "SubjectUserIds" @> ARRAY[{userId}]::uuid[] ORDER BY "Id" FOR UPDATE
                """).ToArrayAsync(ct);
            return rows;
        }
    }
}

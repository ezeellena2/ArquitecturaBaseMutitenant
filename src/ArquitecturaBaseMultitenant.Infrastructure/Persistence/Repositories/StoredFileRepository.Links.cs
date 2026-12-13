using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

internal sealed partial class StoredFileRepository
{
    public Task<bool> TryRetainAsync(StoredFileLink link, CancellationToken ct) => TryRetainBatchAsync([link], ct);

    public async Task<bool> TryRetainBatchAsync(IReadOnlyList<StoredFileLink> links, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = RequirePrivateScope();
        if (links.Count == 0) return true;
        var first = links[0];
        if (links.Any(link => link.FileId != first.FileId || link.Use != first.Use))
            throw new ArgumentException("The batch must retain the same file for the same use.", nameof(links));
        if ((await LockActiveAsync(tenantId, [first.FileId], ct)).Length == 0) return false;

        var ids = links.Select(link => link.Id).ToArray();
        var resourceIds = links.Select(link => link.ResourceId).ToArray();

        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO tenant."StoredFileLinks" ("TenantId", "Id", "FileId", "Use", "ResourceId")
            SELECT {tenantId}, batch."Id", {first.FileId}, {first.Use}, batch."ResourceId"
            FROM unnest({ids}, {resourceIds}) AS batch("Id", "ResourceId")
            WHERE TRUE
            ON CONFLICT ("TenantId", "FileId", "Use", "ResourceId") DO NOTHING
            """, ct);
        return true;
    }

    public async Task<bool> ReleaseRetainedAsync(Guid fileId, string use, Guid resourceId, DateTime releasedAtUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = RequirePrivateScope();
        var locked = await LockActiveAsync(tenantId, [fileId], ct);
        if (locked.Length == 0) return false;

        var deleted = await context.Database.ExecuteSqlAsync($"""
            DELETE FROM tenant."StoredFileLinks"
            WHERE "TenantId" = {tenantId} AND "FileId" = {fileId} AND "Use" = {use} AND "ResourceId" = {resourceId}
            """, ct);
        return deleted > 0 && (await MarkIfUnlinkedAsync(tenantId, locked, releasedAtUtc, ct)).Length != 0;
    }

    private async Task<IReadOnlyList<Guid>> MarkPrimaryReleasedAsync(Guid tenantId, Guid[] fileIds, DateTime releasedAtUtc, CancellationToken ct)
    {
        var locked = await LockActiveAsync(tenantId, fileIds, ct);
        if (locked.Length == 0) return [];

        await context.Database.ExecuteSqlAsync($"""
            UPDATE tenant."StoredFiles" SET "PrimaryReleasedAtUtc" = {releasedAtUtc}
            WHERE "TenantId" = {tenantId} AND "Id" = ANY({locked}) AND "PrimaryReleasedAtUtc" IS NULL
            """, ct);
        return await MarkIfUnlinkedAsync(tenantId, locked, releasedAtUtc, ct);
    }

    // Es una sentencia separada del chequeo de vínculos: así READ COMMITTED toma un snapshot nuevo después de esperar el lock.
    private Task<Guid[]> LockActiveAsync(Guid tenantId, Guid[] fileIds, CancellationToken ct) => context.Database.SqlQuery<Guid>($"""
        SELECT "Id" AS "Value" FROM tenant."StoredFiles"
        WHERE "TenantId" = {tenantId} AND "ReleasedAtUtc" IS NULL AND "Id" = ANY({fileIds})
        ORDER BY "Id" FOR UPDATE
        """).ToArrayAsync(ct);

    private Task<Guid[]> MarkIfUnlinkedAsync(Guid tenantId, Guid[] fileIds, DateTime nowUtc, CancellationToken ct) =>
        context.Database.SqlQuery<Guid>($"""
            UPDATE tenant."StoredFiles" file SET "ReleasedAtUtc" = {nowUtc}
            WHERE file."TenantId" = {tenantId} AND file."Id" = ANY({fileIds}) AND file."PrimaryReleasedAtUtc" IS NOT NULL
            AND NOT EXISTS (SELECT 1 FROM tenant."StoredFileLinks" link WHERE link."TenantId" = file."TenantId" AND link."FileId" = file."Id")
            RETURNING file."Id" AS "Value"
            """).ToArrayAsync(ct);

    private Guid RequirePrivateScope()
    {
        if (tenant.TenantKind != TenantKind.Business) throw new InvalidOperationException("An organization scope is required.");
        return tenant.RequiredTenantId;
    }
}

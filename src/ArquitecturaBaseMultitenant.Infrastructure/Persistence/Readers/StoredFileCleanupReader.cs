using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Files;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

internal sealed class StoredFileCleanupReader(ApplicationDbContext context, ITenantContext tenant) : IStoredFileCleanupReader
{
    public async Task<IReadOnlyList<ReleasedFileRow>> ListReleasedFilesAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken ct)
    {
        if (fileIds.Count == 0) return [];
        var ids = fileIds.ToArray();
        return tenant.TenantId is null
            ? await ReleasedAsync(context.Set<PlatformStoredFile>(), ids, ct)
            : await ReleasedAsync(context.Set<StoredFile>(), ids, ct);
    }

    public async Task<IReadOnlyList<string>> ListReferencedKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        if (keys.Count == 0) return [];
        var candidates = keys.ToArray();
        var found = tenant.TenantId is null
            ? await ReferencedAsync(context.Set<PlatformStoredFile>(), candidates, ct)
            : await ReferencedAsync(context.Set<StoredFile>(), candidates, ct);
        var pending = candidates.ToHashSet(StringComparer.Ordinal);
        var references = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in found)
        {
            if (pending.Contains(row.StorageKey)) references.Add(row.StorageKey);
            if (row.ThumbnailKey is { } thumbnail && pending.Contains(thumbnail)) references.Add(thumbnail);
        }

        return references.ToArray();
    }

    public async Task<IReadOnlyList<Guid>> ListOrganizationsWithReleasedFilesAsync(DateTime cutoffUtc, CancellationToken ct) =>
        await context.Database.SqlQuery<Guid>(
            $"SELECT platform.find_organizations_with_released_files({cutoffUtc}) AS \"Value\"").ToArrayAsync(ct);

    public async Task<IReadOnlyList<ReleasedFileCursorRow>> ListReleasedPageAsync(DateTime cutoffUtc, RetentionCursor? after,
        CancellationToken ct)
    {
        var afterAtUtc = after?.AtUtc ?? DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
        var afterId = after?.Id ?? Guid.Empty;
        const int limit = StoredFileCleanupPolicy.BatchSize;
        // La comparación por tupla conserva el seek en el índice aun cuando se liberó un lote en el mismo instante.
        FormattableString query = tenant.TenantId is { } tenantId
            ? (FormattableString)$"""
                SELECT "ReleasedAtUtc" AS "AtUtc", "Id" FROM tenant."StoredFiles"
                WHERE "TenantId" = {tenantId} AND "ReleasedAtUtc" < {cutoffUtc}
                  AND ("ReleasedAtUtc", "Id") > ({afterAtUtc}, {afterId})
                ORDER BY "ReleasedAtUtc", "Id" LIMIT {limit}
                """
            : (FormattableString)$"""
                SELECT "ReleasedAtUtc" AS "AtUtc", "Id" FROM platform."PlatformStoredFiles"
                WHERE "ReleasedAtUtc" < {cutoffUtc} AND ("ReleasedAtUtc", "Id") > ({afterAtUtc}, {afterId})
                ORDER BY "ReleasedAtUtc", "Id" LIMIT {limit}
                """;
        return await context.Database.SqlQuery<ReleasedFileCursorRow>(query).ToArrayAsync(ct);
    }

    private static Task<ReleasedFileRow[]> ReleasedAsync<T>(DbSet<T> set, Guid[] ids, CancellationToken ct) where T : StoredFileBase =>
        set.AsNoTracking().Where(row => row.ReleasedAtUtc != null && ids.Contains(row.Id))
            .Select(row => new ReleasedFileRow(row.Id, row.StorageKey, row.ThumbnailKey)).ToArrayAsync(ct);

    private static Task<StorageKeys[]> ReferencedAsync<T>(DbSet<T> set, string[] keys, CancellationToken ct) where T : StoredFileBase =>
        set.AsNoTracking().Where(row => keys.Contains(row.StorageKey) || (row.ThumbnailKey != null && keys.Contains(row.ThumbnailKey)))
            .Select(row => new StorageKeys(row.StorageKey, row.ThumbnailKey)).ToArrayAsync(ct);

    private sealed record StorageKeys(string StorageKey, string? ThumbnailKey);
}

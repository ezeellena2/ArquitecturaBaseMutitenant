using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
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

    public async Task<ReleasedFileOwnersRow> FindReleasedFileOwnersAsync(DateTime cutoffUtc, DateTime nowUtc, CancellationToken ct)
    {
        // La condición de Plataforma es la misma que la función aplica a las organizaciones. El 10 es MaxRescueAttempts.
        var owners = await context.Database.SqlQuery<Guid?>($"""
            SELECT id AS "Value" FROM platform.find_organizations_with_released_files({cutoffUtc}, {nowUtc}) AS id
            UNION ALL
            SELECT NULL::uuid AS "Value" WHERE EXISTS (
                SELECT 1 FROM platform."PlatformStoredFiles"
                WHERE "ReleasedAtUtc" < {cutoffUtc} AND "CleanupAttempts" < 10
                    AND ("CleanupDueAtUtc" IS NULL OR "CleanupDueAtUtc" <= {nowUtc}))
            """).ToArrayAsync(ct);
        return new ReleasedFileOwnersRow([.. owners.OfType<Guid>()], owners.Any(owner => owner is null));
    }

    private static Task<ReleasedFileRow[]> ReleasedAsync<T>(DbSet<T> set, Guid[] ids, CancellationToken ct) where T : StoredFileBase =>
        set.AsNoTracking().Where(row => row.ReleasedAtUtc != null && ids.Contains(row.Id))
            .Select(row => new ReleasedFileRow(row.Id, row.StorageKey, row.ThumbnailKey)).ToArrayAsync(ct);

    private static Task<StorageKeys[]> ReferencedAsync<T>(DbSet<T> set, string[] keys, CancellationToken ct) where T : StoredFileBase =>
        set.AsNoTracking().Where(row => keys.Contains(row.StorageKey) || (row.ThumbnailKey != null && keys.Contains(row.ThumbnailKey)))
            .Select(row => new StorageKeys(row.StorageKey, row.ThumbnailKey)).ToArrayAsync(ct);

    private sealed record StorageKeys(string StorageKey, string? ThumbnailKey);
}

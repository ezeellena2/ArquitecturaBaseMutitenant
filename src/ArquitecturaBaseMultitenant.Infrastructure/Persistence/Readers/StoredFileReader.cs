using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

internal sealed class StoredFileReader(ApplicationDbContext context, ITenantContext tenant) : IStoredFileReader
{
    public Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct) =>
        tenant.TenantId is { } tenantId
            ? FindAsync(context.Set<StoredFile>().Where(file => file.TenantId == tenantId), use, fileId, ct)
            : FindAsync(context.Set<PlatformStoredFile>(), use, fileId, ct);

    private static Task<StoredFileReadRow?> FindAsync<T>(IQueryable<T> files, string use, Guid fileId, CancellationToken ct)
        where T : StoredFileBase =>
        files.AsNoTracking()
            .Where(file => file.Id == fileId && file.Use == use && file.ReleasedAtUtc == null)
            .Select(file => new StoredFileReadRow(file.StorageKey, file.ThumbnailKey, file.MediaType, file.FileName))
            .SingleOrDefaultAsync(ct);
}

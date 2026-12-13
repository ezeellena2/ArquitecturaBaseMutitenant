using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

internal sealed class StoredFileReader(ApplicationDbContext context, ITenantContext tenant) : IStoredFileReader
{
    public Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct) =>
        tenant.TenantId is { } tenantId
            ? FindAsync(context.Set<StoredFile>().Where(file => file.TenantId == tenantId && file.PrimaryReleasedAtUtc == null), use, fileId, ct)
            : FindAsync(context.Set<PlatformStoredFile>(), use, fileId, ct);

    public Task<StoredFileReadRow?> FindRetainedAsync(string use, StoredFileReadTarget target, CancellationToken ct) =>
        tenant.TenantKind == TenantKind.Business && tenant.TenantId is { } tenantId
            ? (from link in context.Set<StoredFileLink>().AsNoTracking()
               where link.TenantId == tenantId && link.FileId == target.FileId && link.Use == use && link.ResourceId == target.ResourceId
               join file in context.Set<StoredFile>().AsNoTracking() on new { link.TenantId, link.FileId } equals new { file.TenantId, FileId = file.Id }
               where file.ReleasedAtUtc == null
               select new StoredFileReadRow(file.StorageKey, file.ThumbnailKey, file.MediaType, file.FileName) { Sha256 = file.Sha256 }).SingleOrDefaultAsync(ct)
            : Task.FromResult<StoredFileReadRow?>(null);

    private static Task<StoredFileReadRow?> FindAsync<T>(IQueryable<T> files, string use, Guid fileId, CancellationToken ct)
        where T : StoredFileBase =>
        files.AsNoTracking()
            .Where(file => file.Id == fileId && file.Use == use && file.ReleasedAtUtc == null)
            .Select(file => new StoredFileReadRow(file.StorageKey, file.ThumbnailKey, file.MediaType, file.FileName) { Sha256 = file.Sha256 })
            .SingleOrDefaultAsync(ct);
}

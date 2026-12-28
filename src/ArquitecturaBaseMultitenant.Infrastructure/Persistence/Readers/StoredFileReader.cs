using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee los metadatos de archivos en el alcance de la sesión y de su uso autorizado.</summary>
internal sealed class StoredFileReader(ApplicationDbContext context, ITenantContext tenant, ICurrentUser user) : IStoredFileReader
{
    public Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct)
    {
        // El adjunto es global incluso al entrar como empresa. La propia consulta limita la lectura a su titular.
        if (use == DataExportFile.Use)
        {
            if (user.UserId is not { } owner) return Task.FromResult<StoredFileReadRow?>(null);
            var personal = context.Set<PlatformStoredFile>().Where(file => file.MediaType == FileMediaTypes.Json
                && context.Set<DataExport>().Any(export => export.UserId == owner && export.FileId == file.Id
                    && export.State == DataExportState.Ready));
            return FindAsync(personal, use, fileId, ct);
        }

        return tenant.TenantId is { } tenantId
            ? FindAsync(context.Set<StoredFile>().Where(file => file.TenantId == tenantId && file.PrimaryReleasedAtUtc == null), use, fileId, ct)
            : FindAsync(context.Set<PlatformStoredFile>(), use, fileId, ct);
    }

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

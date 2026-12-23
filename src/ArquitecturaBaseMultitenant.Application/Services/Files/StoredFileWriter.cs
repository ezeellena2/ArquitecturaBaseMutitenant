using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

/// <summary>Registra los metadatos de un archivo en la misma transacción que el vínculo de su dueño.</summary>
public sealed class StoredFileWriter(IStoredFileRepository repository, ITenantContext tenant, TimeProvider clock, IMessageQueue queue)
{
    public StoredFileBase Add(VerifiedFile file)
    {
        if (file.OrganizationId != tenant.TenantId || tenant.TenantKind == TenantKind.Personal)
            throw new InvalidOperationException("The active scope does not own this file.");

        var data = new StoredFileData(file.Use, file.StorageKey, file.ThumbnailKey, file.FileName, file.MediaType,
            file.ByteLength, file.Sha256, file.Width, file.Height);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        StoredFileBase stored = tenant.TenantId is null ? PlatformStoredFile.Create(data, nowUtc) : StoredFile.Create(data, nowUtc);
        repository.Add(stored);
        return stored;
    }

    /// <summary>Libera y encola dentro de la unidad de trabajo que quita el vínculo del dueño.</summary>
    public async Task ReleaseAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken ct)
    {
        if (tenant.TenantKind == TenantKind.Personal)
            throw new InvalidOperationException("The active scope does not own these files.");

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var batch in fileIds.Distinct().Order().Chunk(StoredFileCleanupPolicy.BatchSize))
        {
            var released = await repository.MarkReleasedAsync(batch, nowUtc, ct);
            if (released.Count != 0) await queue.SendAsync(new DeleteStoredFiles(tenant.TenantId, released), ct);
        }
    }

    /// <summary>Vincula un archivo privado existente en la misma UoW que crea el recurso que lo usa.</summary>
    public Task<bool> TryRetainAsync(Guid fileId, string use, Guid resourceId, CancellationToken ct) =>
        repository.TryRetainAsync(StoredFileLink.Create(fileId, use, resourceId), ct);

    /// <summary>Conserva el mismo archivo para todos los recursos sellados en una sola unidad de trabajo.</summary>
    public Task<bool> TryRetainBatchAsync(Guid fileId, string use, IReadOnlyCollection<Guid> resourceIds, CancellationToken ct) =>
        repository.TryRetainBatchAsync([.. resourceIds.Distinct().Select(resourceId => StoredFileLink.Create(fileId, use, resourceId))], ct);

    /// <summary>Suelta el vínculo del recurso. La cola recibe el archivo sólo si también terminó su uso original.</summary>
    public Task ReleaseRetainedAsync(Guid fileId, string use, Guid resourceId, CancellationToken ct) =>
        ReleaseRetainedAsync([(fileId, resourceId)], use, ct);

    public async Task ReleaseRetainedAsync(IReadOnlyCollection<(Guid FileId, Guid ResourceId)> links, string use, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var released = new List<Guid>();
        foreach (var (fileId, resourceId) in links.OrderBy(link => link.FileId).ThenBy(link => link.ResourceId))
            if (await repository.ReleaseRetainedAsync(fileId, use, resourceId, nowUtc, ct)) released.Add(fileId);
        foreach (var batch in released.Chunk(StoredFileCleanupPolicy.BatchSize))
            await queue.SendAsync(new DeleteStoredFiles(tenant.RequiredTenantId, batch), ct);
    }
}

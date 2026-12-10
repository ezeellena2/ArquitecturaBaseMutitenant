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
}

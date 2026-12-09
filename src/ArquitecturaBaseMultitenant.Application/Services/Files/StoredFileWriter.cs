using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Files;

/// <summary>Registra los metadatos de un archivo en la misma transacción que el vínculo de su dueño.</summary>
public sealed class StoredFileWriter(IStoredFileRepository repository, ITenantContext tenant, TimeProvider clock)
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
}

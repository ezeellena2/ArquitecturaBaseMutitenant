using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Destino por la Api. Solo recibe reservas del servidor y deja cada parte pendiente en el diario privado.</summary>
internal sealed class LocalFileUploadGrants(IFileStore store, TimeProvider clock) : IFileUploadGrants
{
    internal const string BlockCategory = "upload-block";

    public FileUploadGrant? Resolve(FileUploadGrant reserved, FileUploadGrant? previous)
    {
        if (!Valid(reserved)) return null;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (previous is not null)
        {
            if (!Valid(previous) || previous.Owner != reserved.Owner || previous.ByteLength != reserved.ByteLength
                || previous.MediaType != reserved.MediaType) return null;
            if (previous.CompletedFileId.HasValue || previous.ExpiresAtUtc > nowUtc) return previous;
            if (previous.GrantId == reserved.GrantId) return null;
        }
        return reserved.CompletedFileId.HasValue || reserved.ExpiresAtUtc > nowUtc ? reserved : null;
    }

    public async Task<FileUploadBlock?> StageAsync(FileUploadGrant grant, int index, Stream content,
        Func<CancellationToken, Task<FileUploadGrant?>> authorizedGrant, CancellationToken ct)
    {
        async Task<bool> AllowedAsync() => await authorizedGrant(ct) == grant
            && clock.GetUtcNow().UtcDateTime < grant.ExpiresAtUtc;

        if (!Valid(grant) || grant.CompletedFileId.HasValue || grant.BlockLength(index) is not { } length
            || !await AllowedAsync()) return null;

        StoredObject staged;
        try
        {
            var file = new FileObject(grant.GrantId, grant.MediaType, length, BlockCategory, grant.Owner.TenantId);
            staged = await store.PutAsync(file, content, ct);
        }
        catch (InvalidDataException)
        {
            // El almacén comprueba la longitud real del flujo y descarta tanto el exceso como la parte truncada.
            return null;
        }

        var accepted = false;
        try
        {
            if (!await AllowedAsync()) return null;
            ct.ThrowIfCancellationRequested();
            accepted = true;
            return new(grant.GrantId, index, length, staged.StorageKey);
        }
        finally
        {
            if (!accepted) await store.DeleteAsync(staged.StorageKey, CancellationToken.None);
        }
    }

    private static bool Valid(FileUploadGrant grant) =>
        grant.GrantId != Guid.Empty && grant.ByteLength > 0 && grant.ExpiresAtUtc.Kind == DateTimeKind.Utc
        && grant.Owner.TenantId != Guid.Empty && grant.Owner.UserId != Guid.Empty && grant.Owner.PeriodId != Guid.Empty
        && !string.IsNullOrWhiteSpace(grant.Owner.Use) && !string.IsNullOrWhiteSpace(grant.MediaType)
        && grant.CompletedFileId != Guid.Empty;
}

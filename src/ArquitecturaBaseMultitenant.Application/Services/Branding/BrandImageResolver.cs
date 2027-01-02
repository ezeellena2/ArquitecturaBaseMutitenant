using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Lee los bytes de una imagen vigente de la organización activa. Quién puede verla lo decide quien llama.</summary>
public sealed class BrandImageResolver(IStoredFileReader files, IFileStore store, IOrganizationBrandReader brands)
{
    internal async Task<BrandImageContent?> FindAsync(Guid key, CancellationToken cancellationToken)
    {
        if (await files.FindActiveAsync(BrandFileUseContributor.Use, key, cancellationToken) is { } file)
            return await ReadAsync(file.StorageKey, file.MediaType, cancellationToken);
        return await brands.FindLegacyLogoAsync(cancellationToken) is { } legacy && legacy.Key == key ? legacy.Content : null;
    }

    internal async Task<BrandImageContent?> ReadAsync(string storageKey, string mediaType, CancellationToken cancellationToken)
    {
        await using var stream = await store.OpenReadAsync(storageKey, cancellationToken);
        if (stream is null) return null;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return new BrandImageContent(buffer.ToArray(), mediaType);
    }
}

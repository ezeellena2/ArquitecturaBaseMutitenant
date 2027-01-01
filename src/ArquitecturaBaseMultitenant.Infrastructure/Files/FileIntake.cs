using System.Net.Mime;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Recibe, verifica, limpia imágenes cuando el uso lo pide y guarda archivos privados fuera de la transacción de base de datos.</summary>
internal sealed class FileIntake(
    IFileStore store,
    IFileStoreMaintenance journal,
    IFileContentInspector inspector,
    IEnumerable<IFileUseContributor> contributors,
    ITenantContext tenant) : IFileIntake
{
    private readonly Dictionary<string, FileUseDefinition> uses =
        contributors.SelectMany(contributor => contributor.Uses).ToDictionary(use => use.Key, StringComparer.Ordinal);

    public async Task<FileIntakeResult> IntakeAsync(string use, Stream content, DeclaredFile declared, long limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        // Ni el MIME declarado ni la clave de uso habilitan la subida de una copia de cuenta.
        if (use == DataExportFile.Use) return FileIntakeResult.Rejected(FileIntakeRejection.UnsupportedType);
        var definition = uses[use];
        if (tenant.TenantKind == TenantKind.Personal) throw new InvalidOperationException("This file use requires an organization or Platform.");
        var imagePolicy = definition.ImageSanitization;
        if (definition.ImageVariants is { } variants)
        {
            if (declared.ImageVariant is not { } variant || !variants.TryGetValue(variant, out imagePolicy) || imagePolicy is null)
                return FileIntakeResult.Rejected(FileIntakeRejection.UnsupportedType);
            // La variante la elige el servicio. El nombre de origen no sale de este pedido.
            declared = declared with { Name = variant };
        }
        else if (declared.ImageVariant is not null)
            return FileIntakeResult.Rejected(FileIntakeRejection.UnsupportedType);

        var organizationId = tenant.TenantId;
        var declaredType = DeclaredMediaType(declared.MediaType);
        var uploadLimit = Math.Min(limit, declaredType is null ? limit : definition.Types.GetValueOrDefault(declaredType) ?? limit);
        if (declared.ByteLength > uploadLimit) return FileIntakeResult.TooLarge(uploadLimit);

        await using var buffered = PrivateFileBuffer.Create();
        var hash = await BufferAsync(content, buffered, uploadLimit, ct);
        if (hash is null) return FileIntakeResult.TooLarge(uploadLimit);
        if (buffered.Length == 0 || declared.ByteLength is { } length && length != buffered.Length)
            return FileIntakeResult.Rejected(FileIntakeRejection.InvalidLength);
        if (!MatchesHash(declared.Sha256, hash)) return FileIntakeResult.Rejected(FileIntakeRejection.HashMismatch);

        var inspected = await InspectAsync(buffered, organizationId, declared, declaredType, ct);
        if (inspected is null) return FileIntakeResult.Rejected(FileIntakeRejection.Damaged);
        if (!definition.Types.TryGetValue(inspected.MediaType, out var typeLimit) || declaredType is not null && declaredType != inspected.MediaType)
            return FileIntakeResult.Rejected(FileIntakeRejection.UnsupportedType);
        var inspectedLimit = Math.Min(limit, typeLimit ?? limit);
        if (buffered.Length > inspectedLimit) return FileIntakeResult.TooLarge(inspectedLimit);

        // Punto de inspección de antivirus (ADR 0075). Instalar un proveedor es parte del lanzamiento.
        return await PrepareAndStoreAsync(definition, imagePolicy, declared, organizationId, buffered, inspected, hash, ct);
    }

    public async Task<VerifiedFile> StoreDataExportAsync(Func<Utf8JsonWriter, CancellationToken, Task> write, CancellationToken ct)
    {
        if (tenant.TenantId is not null || tenant.TenantKind is not null)
            throw new InvalidOperationException("Account exports must be stored outside a tenant scope.");
        if (!uses.TryGetValue(DataExportFile.Use, out var definition) || !definition.Types.ContainsKey(FileMediaTypes.Json))
            throw new InvalidOperationException("Account exports require their registered JSON use.");

        ct.ThrowIfCancellationRequested();
        await using var buffer = PrivateFileBuffer.Create();
        await using (var writer = new Utf8JsonWriter(buffer))
        {
            await write(writer, ct);
            await writer.FlushAsync(ct);
            if (writer.CurrentDepth != 0 || buffer.Length == 0)
                throw new InvalidDataException("The account export is incomplete.");
        }

        buffer.Position = 0;
        var hash = await SHA256.HashDataAsync(buffer, ct);
        var original = await SaveAsync(buffer, FileMediaTypes.Json, null, ct);
        return new VerifiedFile(DataExportFile.Use, original.StorageKey, null, DataExportFile.Name,
            FileMediaTypes.Json, buffer.Length, Convert.ToHexStringLower(hash), null, null, null);
    }

    private Task<FileContentInspection?> InspectAsync(
        Stream buffered,
        Guid? organizationId,
        DeclaredFile declared,
        string? declaredType,
        CancellationToken ct) =>
        organizationId is not null && declared.PreservePdfForPrivateDocumentReview && declaredType == FileMediaTypes.Pdf
            ? inspector.InspectForPrivateDocumentReviewAsync(buffered, ct)
            : inspector.InspectAsync(buffered, ct);

    private async Task<FileIntakeResult> PrepareAndStoreAsync(
        FileUseDefinition definition,
        ImageSanitization? imagePolicy,
        DeclaredFile declared,
        Guid? organizationId,
        Stream buffered,
        FileContentInspection inspected,
        byte[] hash,
        CancellationToken ct)
    {
        if (definition.ImageVariants is not null && inspected.Width is null
            || imagePolicy is { RequirePng: true } && inspected.MediaType != FileMediaTypes.Png)
            return FileIntakeResult.Rejected(FileIntakeRejection.UnsupportedType);

        await using var sanitized = imagePolicy is not null && inspected.Width is not null
            ? PrivateFileBuffer.Create() : null;
        var payload = buffered;
        if (sanitized is not null && imagePolicy is not null)
        {
            var cleaned = await inspector.SanitizeImageAsync(buffered, sanitized, imagePolicy, ct);
            if (cleaned is null || sanitized.Length == 0)
                return FileIntakeResult.Rejected(FileIntakeRejection.Damaged);
            if (imagePolicy.MaxOutputBytes is { } maxBytes && sanitized.Length > maxBytes)
                return FileIntakeResult.TooLarge(maxBytes);
            sanitized.Position = 0;
            hash = await SHA256.HashDataAsync(sanitized, ct);
            sanitized.Position = 0;
            inspected = cleaned;
            payload = sanitized;
        }

        await using var thumbnail = definition.CreateImageThumbnail && inspected.Width is not null
            ? await inspector.CreateThumbnailAsync(payload, ct) : null;
        if (definition.CreateImageThumbnail && inspected.Width is not null && thumbnail is null)
            return FileIntakeResult.Rejected(FileIntakeRejection.Damaged);

        var fileName = sanitized is null ? declared.Name : FileNamePolicy.ForDownload(declared.Name, inspected.MediaType, "image");
        var original = await SaveAsync(payload, inspected.MediaType, organizationId, ct);
        try
        {
            var preview = thumbnail is null ? null : await SaveAsync(thumbnail, FileMediaTypes.Jpeg, organizationId, ct);
            return FileIntakeResult.Accepted(new VerifiedFile(definition.Key, original.StorageKey, preview?.StorageKey, fileName,
                inspected.MediaType, payload.Length, Convert.ToHexStringLower(hash), inspected.Width, inspected.Height, organizationId)
            {
                RelativeLuminance = inspected.RelativeLuminance,
            });
        }
        catch
        {
            await store.DeleteAsync(original.StorageKey, CancellationToken.None);
            throw;
        }
    }

    public async Task ConfirmAsync(VerifiedFile file, CancellationToken ct)
    {
        EnsureOwner(file);
        await journal.ConfirmAsync(file.StorageKey, FileJournal.Category, ct);
        if (file.ThumbnailKey is { } thumbnail) await journal.ConfirmAsync(thumbnail, FileJournal.Category, ct);
    }

    public async Task DiscardAsync(VerifiedFile file, CancellationToken ct)
    {
        EnsureOwner(file);
        await store.DeleteAsync(file.StorageKey, ct);
        if (file.ThumbnailKey is { } thumbnail) await store.DeleteAsync(thumbnail, ct);
    }

    private void EnsureOwner(VerifiedFile file)
    {
        if (file.OrganizationId != tenant.TenantId || tenant.TenantKind == TenantKind.Personal)
            throw new InvalidOperationException("The active scope does not own this file.");
    }

    private Task<StoredObject> SaveAsync(Stream data, string mediaType, Guid? organizationId, CancellationToken ct)
    {
        data.Position = 0;
        return store.PutAsync(new FileObject(Guid.NewGuid(), mediaType, data.Length, FileJournal.Category, organizationId), data, ct);
    }

    private static async Task<byte[]?> BufferAsync(Stream content, Stream buffer, long limit, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[PrivateFileBuffer.BufferSize];
        long total = 0;
        while (true)
        {
            var remaining = limit - total;
            var available = remaining >= bytes.Length ? bytes.Length : (int)remaining + 1;
            var read = await content.ReadAsync(bytes.AsMemory(0, available), ct);
            if (read == 0) break;
            if (read > remaining) return null;
            total += read;
            hash.AppendData(bytes, 0, read);
            await buffer.WriteAsync(bytes.AsMemory(0, read), ct);
        }
        buffer.Position = 0;
        return hash.GetHashAndReset();
    }

    private static string? DeclaredMediaType(string? mediaType)
    {
        if (string.IsNullOrWhiteSpace(mediaType)) return null;
        var separator = mediaType.IndexOf(';');
        var type = (separator < 0 ? mediaType : mediaType[..separator]).Trim().ToLowerInvariant();
        return type switch
        {
            MediaTypeNames.Application.Octet => null,
            "video/3gp" => FileMediaTypes.Video3Gpp,
            "audio/m4a" or "audio/x-m4a" => FileMediaTypes.AudioMp4,
            _ => type,
        };
    }

    private static bool MatchesHash(string? declared, ReadOnlySpan<byte> verified)
    {
        if (declared is null) return true;
        return FileSha256.Decode(declared) is { } expected && CryptographicOperations.FixedTimeEquals(expected, verified);
    }
}

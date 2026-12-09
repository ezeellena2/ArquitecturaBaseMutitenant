using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

internal sealed class FileIntake(
    IFileStore store,
    IFileStoreMaintenance journal,
    IFileContentInspector inspector,
    IEnumerable<IFileUseContributor> contributors,
    ITenantContext tenant) : IFileIntake
{
    private const int BufferSize = 64 * 1024;
    private readonly Dictionary<string, FileUseDefinition> uses =
        contributors.SelectMany(contributor => contributor.Uses).ToDictionary(use => use.Key, StringComparer.Ordinal);

    public async Task<FileIntakeResult> IntakeAsync(string use, Stream content, DeclaredFile declared, long limit, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var definition = uses[use];
        if (tenant.TenantKind == TenantKind.Personal) throw new InvalidOperationException("This file use requires an organization or Platform.");
        var organizationId = tenant.TenantId;
        var declaredType = DeclaredMediaType(declared.MediaType);
        var uploadLimit = Math.Min(limit, declaredType is null ? limit : definition.Types.GetValueOrDefault(declaredType) ?? limit);
        if (declared.ByteLength > uploadLimit) return FileIntakeResult.Rejected(FileIntakeRejection.TooLarge);

        await using var buffered = CreateBuffer();
        var hash = await BufferAsync(content, buffered, uploadLimit, ct);
        if (hash is null) return FileIntakeResult.Rejected(FileIntakeRejection.TooLarge);
        if (buffered.Length == 0 || declared.ByteLength is { } length && length != buffered.Length)
            return FileIntakeResult.Rejected(FileIntakeRejection.InvalidLength);
        if (!MatchesHash(declared.Sha256, hash)) return FileIntakeResult.Rejected(FileIntakeRejection.HashMismatch);
        if (inspector.Inspect(buffered) is not { } inspected)
            return FileIntakeResult.Rejected(FileIntakeRejection.Damaged);
        if (!definition.Types.TryGetValue(inspected.MediaType, out var typeLimit) || declaredType is not null && declaredType != inspected.MediaType)
            return FileIntakeResult.Rejected(FileIntakeRejection.UnsupportedType);
        if (buffered.Length > (typeLimit ?? limit)) return FileIntakeResult.Rejected(FileIntakeRejection.TooLarge);

        // Punto de inspección de antivirus (ADR 0075). Instalar un proveedor es parte del lanzamiento.
        await using var thumbnail = definition.CreateImageThumbnail && inspected.Width is not null
            ? await inspector.CreateThumbnailAsync(buffered, ct) : null;
        if (definition.CreateImageThumbnail && inspected.Width is not null && thumbnail is null)
            return FileIntakeResult.Rejected(FileIntakeRejection.Damaged);
        var original = await SaveAsync(buffered, inspected.MediaType, organizationId, ct);
        try
        {
            var preview = thumbnail is null ? null : await SaveAsync(thumbnail, FileMediaTypes.Jpeg, organizationId, ct);
            return FileIntakeResult.Accepted(new VerifiedFile(use, original.StorageKey, preview?.StorageKey, declared.Name,
                inspected.MediaType, buffered.Length, Convert.ToHexStringLower(hash), inspected.Width, inspected.Height, organizationId));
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

    private static FileStream CreateBuffer()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.ReadWrite, Share = FileShare.None,
            Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose, BufferSize = BufferSize,
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), options);
    }

    private static async Task<byte[]?> BufferAsync(Stream content, Stream buffer, long limit, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[BufferSize];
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
            "application/octet-stream" => null,
            "video/3gp" => FileMediaTypes.Video3Gpp,
            "audio/m4a" or "audio/x-m4a" => FileMediaTypes.AudioMp4,
            _ => type,
        };
    }

    private static bool MatchesHash(string? declared, ReadOnlySpan<byte> verified)
    {
        if (declared is null) return true;
        if (declared.Length is not (44 or 64)) return false;
        try
        {
            var expected = declared.Length == SHA256.HashSizeInBytes * 2
                ? Convert.FromHexString(declared) : Convert.FromBase64String(declared);
            return CryptographicOperations.FixedTimeEquals(expected, verified);
        }
        catch (FormatException) { return false; }
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Lee una parte por vez. La entrada común de archivos solo recibe la salida del saneador, siempre MP4, jamás el original.</summary>
internal sealed class LocalVideoAssembler(IFileStore store, IVideoSanitizer sanitizer, IFileIntake intake, TimeProvider clock) : IVideoAssembler
{
    public async Task<VerifiedFile?> PrepareAsync(VideoUploadParts input, Func<CancellationToken, Task<FileUploadGrant?>> authorizedGrant,
        CancellationToken ct)
    {
        var grant = input.Grant;
        async Task<bool> AllowedAsync() => await authorizedGrant(ct) == grant && clock.GetUtcNow().UtcDateTime < grant.ExpiresAtUtc;

        if (grant.CompletedFileId.HasValue || grant.GrantId == Guid.Empty || !FileMediaTypes.ConvertibleVideos.Contains(grant.MediaType)
            || grant.ByteLength <= 0 || grant.ByteLength > input.MaxBytes || input.MaxDuration <= TimeSpan.Zero
            || grant.BlockLength(input.Blocks.Count).HasValue || !await AllowedAsync()) return null;

        await using var source = PrivateFileBuffer.Create();
        if (!await AssembleAsync(input, source, AllowedAsync, ct)) return null;
        source.Position = 0;
        await using var clean = PrivateFileBuffer.Create();
        var duration = await sanitizer.SanitizeAsync(source, clean, grant.MediaType, input.MaxBytes, ct);
        if (duration is null || duration <= TimeSpan.Zero || duration > input.MaxDuration
            || clean.Length == 0 || clean.Length > input.MaxBytes || !await AllowedAsync()) return null;

        clean.Position = 0;
        var declared = new DeclaredFile("video.mp4", FileMediaTypes.VideoMp4, clean.Length);
        var result = await intake.IntakeAsync(grant.Owner.Use, clean, declared, input.MaxBytes, ct);
        if (result.File is not { } file) return null;

        var transferred = false;
        try
        {
            if (file.OrganizationId != grant.Owner.TenantId || file.Use != grant.Owner.Use || file.MediaType != FileMediaTypes.VideoMp4
                || file.ByteLength != clean.Length || !await AllowedAsync()) return null;
            ct.ThrowIfCancellationRequested();
            transferred = true;
            return file;
        }
        finally
        {
            if (!transferred) await intake.DiscardAsync(file, CancellationToken.None);
        }
    }

    private async Task<bool> AssembleAsync(VideoUploadParts input, Stream source, Func<Task<bool>> allowedAsync, CancellationToken ct)
    {
        var grant = input.Grant;
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var buffer = new byte[PrivateFileBuffer.BufferSize];
        for (var index = 0; index < input.Blocks.Count; index++)
        {
            var block = input.Blocks[index];
            if (block.Index != index || !block.BelongsTo(grant) || string.IsNullOrEmpty(block.StorageKey)
                || !keys.Add(block.StorageKey) || !await allowedAsync()) return false;
            await using var part = await store.OpenReadAsync(block.StorageKey, ct);
            if (part is null || !await CopyPartAsync(part, source, block.Length, buffer, ct)) return false;
        }
        return source.Length == grant.ByteLength && await allowedAsync();
    }

    private static async Task<bool> CopyPartAsync(Stream part, Stream target, int remaining, byte[] buffer, CancellationToken ct)
    {
        while (remaining > 0)
        {
            var count = await part.ReadAsync(buffer.AsMemory(0, Math.Min(remaining, buffer.Length)), ct);
            if (count == 0) return false;
            await target.WriteAsync(buffer.AsMemory(0, count), ct);
            remaining -= count;
        }
        return await part.ReadAsync(buffer.AsMemory(0, 1), ct) == 0;
    }
}

namespace ArquitecturaBaseMultitenant.Application.Models.Files;

/// <summary>Manifiesto ordenado y límites del servidor. El navegador no elige las claves privadas de las partes.</summary>
public sealed record VideoUploadParts(FileUploadGrant Grant, IReadOnlyList<FileUploadBlock> Blocks, long MaxBytes, TimeSpan MaxDuration)
{
    public override string ToString() => nameof(VideoUploadParts);
}

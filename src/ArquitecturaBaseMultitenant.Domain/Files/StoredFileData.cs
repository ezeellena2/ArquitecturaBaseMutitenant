namespace ArquitecturaBaseMultitenant.Domain.Files;

public sealed record StoredFileData(string Use, string StorageKey, string? ThumbnailKey, string FileName, string MediaType,
    long ByteLength, string Sha256, int? Width, int? Height)
{
    public override string ToString() => nameof(StoredFileData);
}

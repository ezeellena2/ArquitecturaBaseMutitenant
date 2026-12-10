namespace ArquitecturaBaseMultitenant.Application.Models.Files;

public sealed record StoredFileReadRow(string StorageKey, string? ThumbnailKey, string MediaType, string FileName)
{
    public override string ToString() => nameof(StoredFileReadRow);
}

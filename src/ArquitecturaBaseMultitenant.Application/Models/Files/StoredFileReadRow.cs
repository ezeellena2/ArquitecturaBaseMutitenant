namespace ArquitecturaBaseMultitenant.Application.Models.Files;

public sealed record StoredFileReadRow(string StorageKey, string? ThumbnailKey, string MediaType, string FileName)
{
    public string? Sha256 { get; init; }
    public override string ToString() => nameof(StoredFileReadRow);
}

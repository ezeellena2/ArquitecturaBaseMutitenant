namespace ArquitecturaBaseMultitenant.Application.Models.Files;

public sealed record ReleasedFileRow(Guid Id, string StorageKey, string? ThumbnailKey)
{
    public override string ToString() => nameof(ReleasedFileRow);
}

public sealed record ReleasedFileCursorRow(DateTime AtUtc, Guid Id);

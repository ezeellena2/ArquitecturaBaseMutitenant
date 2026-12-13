using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Files;

public abstract class StoredFileBase : Entity
{
    public string Use { get; private set; } = string.Empty;
    public string StorageKey { get; private set; } = string.Empty;
    public string? ThumbnailKey { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public string MediaType { get; private set; } = string.Empty;
    public long ByteLength { get; private set; }
    public string Sha256 { get; private set; } = string.Empty;
    public int? Width { get; private set; }
    public int? Height { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? ReleasedAtUtc { get; private set; }

    /// <summary>Cuántas veces el rescate volvió a encolar el borrado. Lo escribe solo su reclamo en SQL.</summary>
    public int CleanupAttempts { get; private set; }

    /// <summary>Antes de este momento el rescate no vuelve sobre el archivo. Null: todavía no pasó.</summary>
    public DateTime? CleanupDueAtUtc { get; private set; }

    protected void Initialize(StoredFileData data, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(data.Use);
        ArgumentException.ThrowIfNullOrWhiteSpace(data.StorageKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(data.MediaType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(data.ByteLength);
        if (data.Sha256.Length != TextLimits.FileSha256 || !data.Sha256.All(char.IsAsciiHexDigit))
            throw new ArgumentException("A SHA-256 digest in hexadecimal is required.", nameof(data));
        if ((data.Width is null) != (data.Height is null) || data.Width <= 0 || data.Height <= 0)
            throw new ArgumentException("Image dimensions are either both positive or both absent.", nameof(data));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));

        Use = data.Use;
        StorageKey = data.StorageKey;
        ThumbnailKey = data.ThumbnailKey;
        FileName = data.FileName;
        MediaType = data.MediaType;
        ByteLength = data.ByteLength;
        Sha256 = data.Sha256;
        Width = data.Width;
        Height = data.Height;
        CreatedAtUtc = nowUtc;
    }
}

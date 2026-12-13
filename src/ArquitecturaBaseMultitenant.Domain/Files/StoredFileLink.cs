using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Files;

/// <summary>Uso privado adicional del mismo archivo. El dueño original se sigue identificando por StoredFile.Use.</summary>
public sealed class StoredFileLink : Entity, ITenantOwned
{
    private StoredFileLink() { }

    public Guid TenantId { get; private set; }
    public Guid FileId { get; private set; }
    public string Use { get; private set; } = string.Empty;
    public Guid ResourceId { get; private set; }

    public static StoredFileLink Create(Guid fileId, string use, Guid resourceId)
    {
        if (fileId == Guid.Empty || resourceId == Guid.Empty) throw new ArgumentException("The file and resource are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(use);
        if (use.Length > TextLimits.FileUse) throw new ArgumentException("The file use is too long.", nameof(use));
        return new StoredFileLink { FileId = fileId, Use = use, ResourceId = resourceId };
    }
}

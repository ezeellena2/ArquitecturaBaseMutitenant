using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Files;

public sealed class StoredFile : StoredFileBase, ITenantOwned
{
    private StoredFile() { }

    public Guid TenantId { get; private set; }
    /// <summary>El uso que registró los bytes terminó. Las referencias privadas pueden conservarlos.</summary>
    public DateTime? PrimaryReleasedAtUtc { get; private set; }

    public static StoredFile Create(StoredFileData data, DateTime nowUtc)
    {
        var file = new StoredFile();
        file.Initialize(data, nowUtc);
        return file;
    }
}

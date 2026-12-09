using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Files;

public sealed class StoredFile : StoredFileBase, ITenantOwned
{
    private StoredFile() { }

    public Guid TenantId { get; private set; }

    public static StoredFile Create(StoredFileData data, DateTime nowUtc)
    {
        var file = new StoredFile();
        file.Initialize(data, nowUtc);
        return file;
    }
}

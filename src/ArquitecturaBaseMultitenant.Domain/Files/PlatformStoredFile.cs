namespace ArquitecturaBaseMultitenant.Domain.Files;

public sealed class PlatformStoredFile : StoredFileBase
{
    private PlatformStoredFile() { }

    public static PlatformStoredFile Create(StoredFileData data, DateTime nowUtc)
    {
        var file = new PlatformStoredFile();
        file.Initialize(data, nowUtc);
        return file;
    }
}

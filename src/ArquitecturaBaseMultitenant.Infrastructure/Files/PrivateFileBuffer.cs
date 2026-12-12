namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Crea un archivo de trabajo exclusivo que se libera cuando termina el stream.</summary>
internal static class PrivateFileBuffer
{
    internal const int BufferSize = 64 * 1024;

    internal static FileStream Create()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous | FileOptions.DeleteOnClose,
            BufferSize = BufferSize,
        };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), options);
    }
}

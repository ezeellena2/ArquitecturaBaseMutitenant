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
            Options = FileOptions.Asynchronous,
            BufferSize = BufferSize,
        };
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        if (OperatingSystem.IsWindows())
        {
            options.Options |= FileOptions.DeleteOnClose;
            return new FileStream(path, options);
        }

        options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var stream = new FileStream(path, options);
        try
        {
            // En Unix el descriptor sigue usable sin nombre y el kernel lo libera aun si termina el lector.
            File.Delete(path);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }
}

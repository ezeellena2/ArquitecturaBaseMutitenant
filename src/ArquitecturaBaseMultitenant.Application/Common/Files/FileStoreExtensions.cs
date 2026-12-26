using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;

namespace ArquitecturaBaseMultitenant.Application.Common.Files;

/// <summary>Un archivo que el almacén deja colgado gasta su propio plazo y no el de los que siguen.</summary>
public static class FileStoreExtensions
{
    /// <summary>Borra el archivo, o falla si el almacén no contesta dentro de ese plazo.</summary>
    public static async Task DeleteWithinAsync(this IFileStore files, string storageKey, TimeSpan limit, TimeProvider clock, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(files);
        using var timeout = new CancellationTokenSource(limit, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await files.DeleteAsync(storageKey, linked.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new TimeoutException("The file storage did not answer in time.");
        }
    }
}

using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Deja en el disco lo mismo que una caída en medio de una subida: sube el archivo entero y deshace el último cambio de nombre
/// que no llegó a hacerse. Así los nombres salen del almacén y no de la prueba. Devuelve la ruta de lo que quedó.
/// </summary>
internal static class InterruptedUpload
{
    private const string Pending = ".pending";

    /// <summary>La anotación quedó escrita sin renombrar y el contenido no empezó.</summary>
    public static async Task<string> BeforeTheJournalAsync(IFileStore store, string root, string category, Guid? ownerId,
        DateTime atUtc, CancellationToken ct)
    {
        var path = await PutAsync(store, root, category, ownerId, ct);
        File.Delete(path);
        var journal = Assert.Single(Directory.GetFiles(root, Path.GetFileName(path) + ".*"));
        File.Move(journal, journal + Pending);
        File.SetLastWriteTimeUtc(journal + Pending, atUtc);
        return journal + Pending;
    }

    /// <summary>La anotación ya vale y el contenido quedó a medio escribir.</summary>
    public static async Task<string> WhileWritingAsync(IFileStore store, string root, string category, Guid? ownerId,
        DateTime atUtc, CancellationToken ct)
    {
        var path = await PutAsync(store, root, category, ownerId, ct);
        File.Move(path, path + Pending);
        foreach (var left in Directory.GetFiles(root, Path.GetFileName(path) + ".*")) File.SetLastWriteTimeUtc(left, atUtc);
        return path + Pending;
    }

    private static async Task<string> PutAsync(IFileStore store, string root, string category, Guid? ownerId, CancellationToken ct)
    {
        using var content = new MemoryStream([1, 2, 3]);
        var saved = await store.PutAsync(new FileObject(Guid.NewGuid(), "image/png", content.Length, category, ownerId), content, ct);
        return Path.Combine(root, saved.StorageKey);
    }
}

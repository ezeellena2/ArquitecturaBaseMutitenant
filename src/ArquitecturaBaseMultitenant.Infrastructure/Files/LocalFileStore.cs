using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Ubicación privada y herramientas locales configuradas por la instalación.</summary>
public sealed class LocalFileStoreOptions
{
    public string VideoToolDirectory { get; set; } = string.Empty;
    public string RootPath { get; set; } = Path.Combine(Path.GetTempPath(), "arquitectura-private-files");
}

/// <summary>Guarda contenido y anotaciones de cargas incompletas fuera del sitio público.</summary>
internal sealed class LocalFileStore(IOptions<LocalFileStoreOptions> options) : IFileStore, IFileStoreMaintenance
{
    private const string PlatformOwner = "platform";

    public async Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(file.ByteLength);
        var key = Guid.NewGuid().ToString("N");
        var path = Resolve(key);
        var temporary = path + ".pending";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var journal = Journal(key, file.Category);
        var pendingJournal = journal + ".pending";
        try
        {
            var owner = file.Category == FileJournal.Category ? file.OrganizationId?.ToString("N") ?? PlatformOwner : string.Empty;
            await File.WriteAllTextAsync(pendingJournal, owner, cancellationToken);
            File.Move(pendingJournal, journal);
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                var buffer = new byte[81920];
                long total = 0;
                int count;
                while ((count = await content.ReadAsync(buffer, cancellationToken)) != 0)
                {
                    total += count;
                    if (total > file.ByteLength) throw new InvalidDataException("The content length changed.");
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                }
                if (total != file.ByteLength) throw new InvalidDataException("The content length changed.");
                await output.FlushAsync(cancellationToken);
            }
            File.Move(temporary, path);
            return new StoredObject(key);
        }
        catch { File.Delete(temporary); File.Delete(journal); File.Delete(pendingJournal); throw; }
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = Resolve(storageKey);
        try { return Task.FromResult<Stream?>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, FileOptions.Asynchronous)); }
        catch (FileNotFoundException) { return Task.FromResult<Stream?>(null); }
        catch (DirectoryNotFoundException) { return Task.FromResult<Stream?>(null); }
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = Resolve(storageKey);
        File.Delete(path);
        File.Delete(path + ".pending");
        var root = Path.GetDirectoryName(path)!;
        if (Directory.Exists(root))
            foreach (var journal in Directory.EnumerateFiles(root, storageKey + ".*.unconfirmed*")) File.Delete(journal);
        return Task.CompletedTask;
    }

    public Task ConfirmAsync(string storageKey, string category, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        File.Delete(Journal(storageKey, category));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListUnconfirmedAsync(string category, DateTime cutoffUtc, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var root = Path.GetDirectoryName(Journal(Guid.Empty.ToString("N"), category))!;
        if (!Directory.Exists(root)) return Task.FromResult<IReadOnlyList<string>>([]);
        return Task.FromResult<IReadOnlyList<string>>(OldJournalPaths(root, category, cutoffUtc).Order(StringComparer.Ordinal).Take(StoredFileCleanupPolicy.BatchSize)
            .Select(path => Path.GetFileName(path)[..32]).ToArray());
    }

    public async Task<IReadOnlyList<UnconfirmedFile>> ListUnconfirmedFilesAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        await foreach (var page in ReadUnconfirmedFilePagesAsync(cutoffUtc, ct))
            return page;

        return [];
    }

    public async IAsyncEnumerable<IReadOnlyList<UnconfirmedFile>> ReadUnconfirmedFilePagesAsync(DateTime cutoffUtc,
        [EnumeratorCancellation] CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var root = Path.GetDirectoryName(Journal(Guid.Empty.ToString("N"), FileJournal.Category))!;
        if (!Directory.Exists(root)) yield break;

        // Conserva el cursor de la enumeración aunque una clave de una página no se haya podido limpiar.
        var journalSuffix = "." + FileJournal.Category + ".unconfirmed";
        var page = new List<UnconfirmedFile>(StoredFileCleanupPolicy.BatchSize);
        foreach (var path in OldJournalPaths(root, FileJournal.Category, cutoffUtc))
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            if (name.Length != 32 + journalSuffix.Length || !Guid.TryParseExact(name.AsSpan(0, 32), "N", out _)) continue;
            var owner = await ReadOwnerAsync(path, ct);
            if (owner is null) continue;
            page.Add(new UnconfirmedFile(name[..32],
                owner == PlatformOwner ? null : Guid.ParseExact(owner, "N")));
            if (page.Count < StoredFileCleanupPolicy.BatchSize) continue;

            yield return page;
            page = new List<UnconfirmedFile>(StoredFileCleanupPolicy.BatchSize);
        }

        if (page.Count > 0) yield return page;
    }

    public Task DiscardInterruptedAsync(string category, DateTime cutoffUtc, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var root = Path.GetDirectoryName(Journal(Guid.Empty.ToString("N"), category))!;
        if (!Directory.Exists(root)) return Task.CompletedTask;
        // Se borra por su ruta, nunca por la clave: si una subida lo renombra justo ahora, no hay nada que borrar y sigue.
        foreach (var path in OldJournalPaths(root, category, cutoffUtc, ".pending")) File.Delete(path);
        return Task.CompletedTask;
    }

    private static IEnumerable<string> OldJournalPaths(string root, string category, DateTime cutoffUtc, string suffix = "") =>
        Directory.EnumerateFiles(root, "*." + category + ".unconfirmed" + suffix)
            .Where(path => File.GetLastWriteTimeUtc(path) <= cutoffUtc);

    private static async Task<string?> ReadOwnerAsync(string path, CancellationToken ct)
    {
        try
        {
            var value = await File.ReadAllTextAsync(path, ct);
            return value == PlatformOwner || Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty ? value : null;
        }
        catch (FileNotFoundException) { return null; }
    }

    private string Journal(string key, string category)
    {
        if (category.Length is < 1 or > 60 || category.Any(value => !char.IsAsciiLetterOrDigit(value) && value != '-'))
            throw new ArgumentException("A technical category is required.", nameof(category));
        return Resolve(key) + "." + category + ".unconfirmed";
    }

    private string Resolve(string key)
    {
        if (key.Length != 32 || !Guid.TryParseExact(key, "N", out _)) throw new ArgumentException("An opaque storage key is required.", nameof(key));
        var root = Path.GetFullPath(options.Value.RootPath);
        if (root.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains("wwwroot", StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Private files cannot use a web root.");
        for (var directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Private storage cannot traverse symbolic links.");
        var path = Path.Combine(root, key);
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Private storage cannot traverse symbolic links.");
        return path;
    }
}

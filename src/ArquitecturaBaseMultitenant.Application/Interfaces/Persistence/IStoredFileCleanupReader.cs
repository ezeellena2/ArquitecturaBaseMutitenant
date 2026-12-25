using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IStoredFileCleanupReader
{
    Task<IReadOnlyList<ReleasedFileRow>> ListReleasedFilesAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken ct);
    Task<IReadOnlyList<string>> ListReferencedKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct);
    Task<ReleasedFileOwnersRow> FindReleasedFileOwnersAsync(DateTime cutoffUtc, DateTime nowUtc, CancellationToken ct);
}

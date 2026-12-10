using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IStoredFileCleanupReader
{
    Task<IReadOnlyList<ReleasedFileRow>> ListReleasedFilesAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken ct);
    Task<IReadOnlyList<string>> ListReferencedKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListOrganizationsWithReleasedFilesAsync(DateTime cutoffUtc, CancellationToken ct);
    Task<IReadOnlyList<ReleasedFileCursorRow>> ListReleasedPageAsync(DateTime cutoffUtc, RetentionCursor? after, CancellationToken ct);
}

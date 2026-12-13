using ArquitecturaBaseMultitenant.Domain.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IStoredFileRepository
{
    void Add(StoredFileBase file);
    Task<IReadOnlyList<Guid>> MarkReleasedAsync(IReadOnlyCollection<Guid> fileIds, DateTime releasedAtUtc, CancellationToken ct);
    Task<bool> TryRetainAsync(StoredFileLink link, CancellationToken ct);
    Task<bool> TryRetainBatchAsync(IReadOnlyList<StoredFileLink> links, CancellationToken ct);
    Task<bool> ReleaseRetainedAsync(Guid fileId, string use, Guid resourceId, DateTime releasedAtUtc, CancellationToken ct);
    Task DeleteReleasedAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken ct);
}

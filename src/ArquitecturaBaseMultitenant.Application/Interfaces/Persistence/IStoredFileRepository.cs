using ArquitecturaBaseMultitenant.Domain.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IStoredFileRepository
{
    void Add(StoredFileBase file);
    Task<IReadOnlyList<Guid>> MarkReleasedAsync(IReadOnlyCollection<Guid> fileIds, DateTime releasedAtUtc, CancellationToken ct);
    Task DeleteReleasedAsync(IReadOnlyCollection<Guid> fileIds, CancellationToken ct);
}

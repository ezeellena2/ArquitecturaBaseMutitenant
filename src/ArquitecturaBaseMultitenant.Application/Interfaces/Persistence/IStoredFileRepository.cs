using ArquitecturaBaseMultitenant.Application.Models.Files;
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

    /// <summary>
    /// Toma una página de archivos liberados antes del corte a los que ya les toca otro rescate, les suma el intento y les
    /// corre la próxima vez. El mensaje se manda en la misma unidad de trabajo.
    /// </summary>
    Task<IReadOnlyList<RescuedFileRow>> ClaimReleasedPageAsync(DateTime cutoffUtc, DateTime nowUtc, CancellationToken ct);
}

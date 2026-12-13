using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IStoredFileReader
{
    Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct);
    Task<StoredFileReadRow?> FindRetainedAsync(string use, StoredFileReadTarget target, CancellationToken ct) =>
        Task.FromResult<StoredFileReadRow?>(null);
}

using ArquitecturaBaseMultitenant.Application.Models.Files;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IStoredFileReader
{
    Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct);
}

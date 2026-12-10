using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

public interface IStoredFileService
{
    Task<Result<StoredFileResponse>> OpenAsync(string use, StoredFileReadTarget target,
        StoredFileVariant variant, CancellationToken ct);
}

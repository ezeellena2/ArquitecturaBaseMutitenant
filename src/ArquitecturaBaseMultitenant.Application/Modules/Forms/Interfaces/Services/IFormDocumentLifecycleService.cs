using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentLifecycleService
{
    Task<Result<VersionResponse>> DiscardAsync(Guid id, uint version, CancellationToken ct);
    Task<Result<VersionResponse>> ReopenAsync(Guid id, uint version, CancellationToken ct);
}

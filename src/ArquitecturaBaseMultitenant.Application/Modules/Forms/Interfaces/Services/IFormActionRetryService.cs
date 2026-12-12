using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormActionRetryService
{
    Task<Result<VersionResponse>> RetryAsync(Guid definitionId, Guid recordId, Guid executionId, uint version, CancellationToken ct);
    Task<Result<VersionResponse>> RetryRecipientAsync(Guid definitionId, Guid recordId, Guid executionId, Guid recipientId,
        uint version, CancellationToken ct);
}

using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

public interface IDurableIdempotencyService
{
    Task<Result<IdempotentReference?>> ValidateAsync(IdempotentRequest request, CancellationToken cancellationToken);

    Task<Result<IdempotentReplayResponse>> ReplayAsync(string kind, Guid targetId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<Guid>>> ListTenantsWithExpiredAsync(CancellationToken cancellationToken);

    Task<Result<int>> PurgeExpiredBatchAsync(int batchSize, CancellationToken cancellationToken);
}

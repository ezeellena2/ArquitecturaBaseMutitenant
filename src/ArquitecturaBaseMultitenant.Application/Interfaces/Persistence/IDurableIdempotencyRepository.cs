using ArquitecturaBaseMultitenant.Domain.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IDurableIdempotencyRepository
{
    void Add(DurableIdempotencyBinding binding);

    void AddPlatform(PlatformDurableIdempotencyBinding binding);

    Task<int> DeleteExpiredAsync(DateTime expiredBeforeUtc, int limit, CancellationToken cancellationToken);

    Task RemoveByOwnerAsync(Guid ownerUserId, CancellationToken cancellationToken);
}

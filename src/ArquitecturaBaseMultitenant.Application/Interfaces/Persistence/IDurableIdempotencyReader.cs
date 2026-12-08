using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IDurableIdempotencyReader
{
    Task<DurableIdempotencyBindingRow?> FindByKeyAsync(Guid ownerUserId, Guid key, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListTenantIdsWithExpiredAsync(DateTime expiredBeforeUtc, CancellationToken cancellationToken);
}

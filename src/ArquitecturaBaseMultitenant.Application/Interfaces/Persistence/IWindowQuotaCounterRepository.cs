using ArquitecturaBaseMultitenant.Application.Models.Quotas;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Persistencia obligatoria de las cuotas de la organización activa.</summary>
public interface IWindowQuotaCounterRepository
{
    Task<IReadOnlyList<int>> LockAsync(IReadOnlyList<WindowQuotaBucket> buckets, CancellationToken ct);
    Task IncrementAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, CancellationToken ct);
    Task ReleaseAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, DateTime nowUtc, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListOrganizationsWithExpiredAsync(DateTime nowUtc, CancellationToken ct);
    Task<int> DeleteExpiredAsync(DateTime nowUtc, int batchSize, CancellationToken ct);
}

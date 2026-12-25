using ArquitecturaBaseMultitenant.Application.Models.Quotas;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Persistencia obligatoria de las cuotas de la organización activa.</summary>
public interface IWindowQuotaCounterRepository
{
    /// <summary>
    /// Toma cada cubo y devuelve lo que ya gastó su sujeto: lo del cubo más lo de sus otros días civiles que en
    /// <paramref name="nowUtc"/> no terminaron, así cambiar la zona de la organización no habilita más que el tope.
    /// </summary>
    Task<IReadOnlyList<int>> LockAsync(IReadOnlyList<WindowQuotaBucket> buckets, DateTime nowUtc, CancellationToken ct);
    Task IncrementAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, CancellationToken ct);
    Task ReleaseAsync(IReadOnlyList<WindowQuotaKey> keys, int amount, DateTime nowUtc, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListOrganizationsWithExpiredAsync(DateTime nowUtc, CancellationToken ct);
    Task<int> DeleteExpiredAsync(DateTime nowUtc, int batchSize, CancellationToken ct);
}

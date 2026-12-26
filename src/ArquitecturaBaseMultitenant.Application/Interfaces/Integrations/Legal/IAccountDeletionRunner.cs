using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;

/// <summary>
/// Cumple lo que toca de una baja, con cada paso en su propio alcance y su transacción: lo que ya se limpió queda hecho aunque el paso
/// siguiente falle.
/// </summary>
public interface IAccountDeletionRunner
{
    /// <summary>Borra la cuenta si su baja venció. Devuelve cuándo volver a intentar, o null si no queda nada.</summary>
    Task<Result<DateTime?>> DeleteAccountAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Reemplaza las copias de ese espacio personal cuya retención terminó. La que falla no frena a las demás. Devuelve cuándo volver a
    /// intentar, o null si no queda ninguna vencida.
    /// </summary>
    Task<Result<DateTime?>> ReplaceRetainedCopiesAsync(Guid consumerTenantId, CancellationToken ct);
}

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;

/// <summary>
/// Cumple lo que toca de una baja, con cada paso en su propio alcance y su transacción: lo que ya se limpió queda hecho aunque el paso
/// siguiente falle. Una falla se registra y se vuelve a intentar más tarde: algunas se destraban con lo que haga una persona, así que nunca
/// se abandona.
/// </summary>
public interface IAccountDeletionRunner
{
    /// <summary>Borra la cuenta si su baja venció. Devuelve cuándo volver a intentar, o null si no queda nada.</summary>
    Task<DateTime?> DeleteAccountAsync(Guid userId, CancellationToken ct);

    /// <summary>
    /// Reemplaza las copias de ese espacio personal cuya retención terminó. La que falla no frena a las demás. Devuelve cuándo volver a
    /// intentar, o null si no queda ninguna vencida.
    /// </summary>
    Task<DateTime?> ReplaceRetainedCopiesAsync(Guid consumerTenantId, CancellationToken ct);
}

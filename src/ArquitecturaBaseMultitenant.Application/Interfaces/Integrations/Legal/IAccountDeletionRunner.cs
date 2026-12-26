namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;

/// <summary>
/// Cumple lo que toca de una baja, con cada paso en su propio alcance y su transacción: lo que ya se limpió queda hecho aunque el paso
/// siguiente falle. Una falla se registra y se vuelve a intentar más tarde, con su propio aviso: algunas se destraban con lo que haga una
/// persona, así que nunca se abandona.
/// </summary>
public interface IAccountDeletionRunner
{
    /// <summary>Borra la cuenta si su baja venció y nadie la tiene.</summary>
    Task DeleteAccountAsync(Guid userId, CancellationToken ct);

    /// <summary>Reemplaza las copias de ese espacio personal que tocan ahora. La que falla no frena a las demás.</summary>
    Task ReplaceRetainedCopiesAsync(Guid consumerTenantId, CancellationToken ct);
}

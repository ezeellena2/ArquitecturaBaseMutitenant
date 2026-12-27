namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

/// <summary>
/// Encola el turno de una organización solo si no tiene otro vigente (ADR 0080 §2): cada organización y cola tiene a lo
/// sumo una marca, con el id del turno que la tiene y un vencimiento, compartida entre copias. Encolar pone la marca con un
/// id nuevo y manda el turno con ese id, en la transacción en curso; si ya había marca, no manda nada. El turno común la
/// sostiene mientras trabaja y la suelta al terminar. Si la marca no se puede leer ni escribir, abre: encola igual, porque
/// una organización nunca se queda sin turno (un turno de más se descarta cuando otro tiene la marca).
/// </summary>
public interface IOrganizationTurnQueue
{
    /// <summary>
    /// Arma con <paramref name="create"/> el turno con un id nuevo y, si su organización no tiene otro vigente, lo marca y lo
    /// encola con <paramref name="delay"/> en la transacción en curso; devuelve el turno encolado, o null si ya había otro.
    /// Si la transacción no se confirma, la marca se suelta sola; sin transacción, quien llamó la suelta con
    /// <see cref="ReleaseAsync{TTurn}"/>.
    /// </summary>
    Task<TTurn?> TrySendAsync<TTurn>(Func<Guid, TTurn> create, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage;

    /// <summary>
    /// Como el otro, para un mensaje con varios carriles por organización: <paramref name="create"/> recibe el id y el carril
    /// libre que tomó la marca; null si todos los carriles tienen un turno vigente.
    /// </summary>
    Task<TTurn?> TrySendAsync<TTurn>(Func<Guid, int, TTurn> create, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage;

    /// <summary>Encola el sucesor en su propio carril sin tomar bloqueos sobre los demás.</summary>
    Task<TTurn?> TrySendOnLaneAsync<TTurn>(Func<Guid, int, TTurn> create, int lane, TimeSpan delay, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage;

    /// <summary>
    /// Como el primero, pero la marca pasa a este aunque haya otro vigente: al recuperar la cola, ese se pudo perder con la suya puesta. Si no se
    /// había perdido, llega y no empieza. Solo para un aviso que mira todo lo de su organización (<see cref="TryStartAsync"/>).
    /// </summary>
    Task ReplaceAsync<TTurn>(Func<Guid, TTurn> create, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage;

    /// <summary>
    /// Empieza un aviso que mira todo lo de su organización y no lleva ítems propios (ADR 0080, enmienda del trabajo 12): comprueba que sea el
    /// vigente y suelta la marca en la misma transacción, así lo que cambie desde acá deja el suyo. False si otro lo reemplazó, que mira lo
    /// mismo. Con la marca ya suelta también empieza: es la reentrega de uno que se cortó.
    /// </summary>
    Task<bool> TryStartAsync(IOrganizationTurnMessage turn, CancellationToken ct);

    /// <summary>Dentro de la transacción del relevo, suelta la marca vigente. False si otro turno ya tomó su lugar.</summary>
    Task<bool> TryReleaseForHandoffAsync(IOrganizationTurnMessage turn, Guid turnId, CancellationToken ct);

    /// <summary>Suelta la marca de <paramref name="turn"/>, solo si sigue siendo suya.</summary>
    Task ReleaseAsync<TTurn>(TTurn turn, CancellationToken ct)
        where TTurn : class, IOrganizationTurnMessage;
}

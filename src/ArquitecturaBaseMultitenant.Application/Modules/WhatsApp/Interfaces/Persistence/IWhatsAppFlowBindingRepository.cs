using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Escritura transaccional de <see cref="WhatsAppFlowBinding"/> bajo bloqueo de fila (E14, §6.4 y B6).</summary>
public interface IWhatsAppFlowBindingRepository
{
    Task<WhatsAppFlowBinding?> GetForUpdateAsync(Guid bindingId, CancellationToken ct);

    Task<WhatsAppFlowBinding?> GetByVersionAndWabaForUpdateAsync(Guid versionId, string wabaId, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowBinding>> ListByPublicationForUpdateAsync(Guid publicationId, CancellationToken ct);

    /// <summary>Bloquea los vínculos pedidos, salteando los que otra transacción tiene tomados (E17, B9).</summary>
    Task<IReadOnlyList<WhatsAppFlowBinding>> ListForUpdateAsync(IReadOnlyCollection<Guid> bindingIds, CancellationToken ct);

    /// <summary>
    /// Bloquea, salteando los tomados y los de <paramref name="skipped"/>, hasta <paramref name="limit"/> vínculos marcados para deprecar
    /// («Pendiente» o «Sin confirmar») a los que ya les toca, del que espera hace más al que menos (E17, B9).
    /// </summary>
    Task<IReadOnlyList<WhatsAppFlowBinding>> ListDeprecationDueForUpdateAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, int limit,
        CancellationToken ct);

    /// <summary>Si queda alguno de esos, también tomado por otra transacción.</summary>
    Task<bool> HasDeprecationDueAsync(DateTime nowUtc, IReadOnlyCollection<Guid> skipped, CancellationToken ct);

    /// <summary>
    /// Los vínculos de los envíos que esa persona pudo contestar a esa hora por ese número, con su fecha, si se están retirando y ya les tocaba en
    /// <paramref name="dueUtc"/>: solo pueden estar esperando una respuesta. Los bloquea para compartir, marcados o no, y recién entonces los
    /// mira; a los que esperan los toma además de a uno por vez. Quien registra la espera toma el vínculo para escribir y después lee los
    /// envíos: así, en los dos órdenes, uno ve lo que hizo el otro.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, DateTime>> LockWaitingForReplyAsync(Guid channelId, string waId, DateTime occurredAtUtc, DateTime dueUtc, CancellationToken ct);

    void Add(WhatsAppFlowBinding binding);
}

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
    /// Bloquea, salteando los tomados, hasta <paramref name="limit"/> vínculos marcados para deprecar («Pendiente» o «Sin confirmar»)
    /// a los que ya les toca, del que espera hace más al que menos (E17, B9).
    /// </summary>
    Task<IReadOnlyList<WhatsAppFlowBinding>> ListDeprecationDueForUpdateAsync(DateTime nowUtc, int limit, CancellationToken ct);

    void Add(WhatsAppFlowBinding binding);
}

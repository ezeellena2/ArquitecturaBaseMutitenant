using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Escritura transaccional de <see cref="WhatsAppFlowBinding"/> bajo bloqueo de fila (E14, §6.4 y B6).</summary>
public interface IWhatsAppFlowBindingRepository
{
    Task<WhatsAppFlowBinding?> GetForUpdateAsync(Guid bindingId, CancellationToken ct);

    Task<WhatsAppFlowBinding?> GetByVersionAndWabaForUpdateAsync(Guid versionId, string wabaId, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowBinding>> ListByPublicationForUpdateAsync(Guid publicationId, CancellationToken ct);

    void Add(WhatsAppFlowBinding binding);
}

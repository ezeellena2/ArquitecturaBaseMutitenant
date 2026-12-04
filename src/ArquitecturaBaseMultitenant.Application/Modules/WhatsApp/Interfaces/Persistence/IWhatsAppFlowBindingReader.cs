using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Consultas sin seguimiento de vínculos de Flow por publicación o versión sellada (E14, §6.4 y B6).</summary>
public interface IWhatsAppFlowBindingReader
{
    Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByPublicationAsync(Guid publicationId, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByVersionAsync(Guid versionId, CancellationToken ct);

    Task<IReadOnlySet<string>> ListPublishedWabaIdsAsync(Guid versionId, CancellationToken ct);

    Task<IReadOnlySet<Guid>> ListPublishedVersionIdsAsync(IReadOnlyCollection<Guid> versionIds, string wabaId, CancellationToken ct);

    Task<WhatsAppFlowBindingRow?> FindPublishedAsync(Guid versionId, string wabaId, CancellationToken ct);

    Task<WhatsAppFlowBindingRow?> FindByIdAsync(Guid bindingId, CancellationToken ct);
}

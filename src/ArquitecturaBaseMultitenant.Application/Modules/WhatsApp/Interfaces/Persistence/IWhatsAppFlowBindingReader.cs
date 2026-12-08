using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>Consultas sin seguimiento de vínculos de Flow por publicación o versión sellada (E14, §6.4 y B6).</summary>
public interface IWhatsAppFlowBindingReader
{
    Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByPublicationAsync(Guid publicationId, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByVersionAsync(Guid versionId, CancellationToken ct);

    Task<IReadOnlySet<string>> ListPublishedWabaIdsAsync(Guid versionId, CancellationToken ct);

    Task<IReadOnlySet<Guid>> ListPublishedVersionIdsAsync(IReadOnlyCollection<Guid> versionIds, string wabaId, CancellationToken ct);

    /// <summary>
    /// El vínculo publicado y sin marcar para deprecar de la versión en esa WABA, con bloqueo compartido, para mandar una sesión: así la
    /// reserva de la deprecación, que lo bloquea para comprobar que no queden sesiones, ve la que se está creando (E17, B9).
    /// </summary>
    Task<WhatsAppFlowBindingRow?> FindPublishedAsync(Guid versionId, string wabaId, CancellationToken ct);

    /// <summary>
    /// Hasta <paramref name="limit"/> vínculos publicados, sin marcar para deprecar y con la mirada vencida (o nunca mirados), para
    /// preguntarle a Forms si su versión ya no se usa (E17, B9).
    /// </summary>
    Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementCheckDueAsync(DateTime nowUtc, int limit, CancellationToken ct);

    Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementCheckDueAsync(
        DateTime nowUtc,
        int limit,
        bool includeDeferred,
        CancellationToken ct) =>
        ListRetirementCheckDueAsync(nowUtc, limit, ct);

    Task<WhatsAppFlowBindingRow?> FindByIdAsync(Guid bindingId, CancellationToken ct);

    /// <summary>
    /// Los vínculos con un Flow publicado de las versiones pedidas, en una sola consulta, con en qué va su deprecación (E17, B12): lo
    /// que Forms muestra de los envíos abiertos y del retiro. Un vínculo sin Flow en Meta no aparece.
    /// </summary>
    Task<IReadOnlyList<WhatsAppFlowRetirementRow>> ListRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);
}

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
    /// Hasta <paramref name="limit"/> vínculos de la organización con un Flow que pudo quedar publicado, sin marcar o con el retiro sin
    /// terminar, por id desde <paramref name="after"/> (E17, B9).
    /// </summary>
    Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementPageAsync(Guid? after, int limit, CancellationToken ct);

    /// <summary>De esas versiones, los vínculos con un Flow que pudo quedar publicado y todavía sin marcar.</summary>
    Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListUnmarkedAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);

    Task<WhatsAppFlowBindingRow?> FindByIdAsync(Guid bindingId, CancellationToken ct);

    /// <summary>
    /// Los vínculos con un Flow publicado de las versiones pedidas, en una sola consulta, con en qué va su deprecación (E17, B12): lo
    /// que Forms muestra de los envíos abiertos y del retiro. Un vínculo sin Flow en Meta no aparece.
    /// </summary>
    Task<IReadOnlyList<WhatsAppFlowRetirementRow>> ListRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);

    /// <summary>
    /// Desde Plataforma, hasta <paramref name="limit"/> organizaciones después de <paramref name="after"/> con un retiro sin terminar, o
    /// con un vínculo en uso que la versión anterior dejó con fecha para volver a mirarlo.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListOrganizationsWithOpenDeprecationAsync(Guid? after, int limit, CancellationToken ct);
}

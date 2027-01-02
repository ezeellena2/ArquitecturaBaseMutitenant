using System.Resources;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;

/// <summary>
/// El área que produce novedades dice cuáles son suyas, sobre qué orígenes puede verlas todavía esa persona y a dónde llevan.
/// El texto sale de <see cref="Texts"/>, con la clave <c>Notice.&lt;tipo&gt;</c> y las etiquetas <c>{subject}</c> y <c>{label}</c>.
/// </summary>
public interface INoticeHistorySource
{
    /// <summary>Los tipos que guarda. Cada uno pertenece a una sola fuente.</summary>
    IReadOnlyList<string> Kinds { get; }

    /// <summary>La clave del módulo, o null en el núcleo. Apagado, sus novedades no se leen.</summary>
    string? Module => null;

    /// <summary>Nombra en <c>Notice.Source.&lt;área&gt;</c> lo que no se pudo leer.</summary>
    string Area { get; }

    ResourceManager Texts { get; }

    /// <summary>Si esa persona puede ver algo de esta área. Se pregunta antes de consultar: solo entonces se nombra lo que faltó.</summary>
    Task<bool> HasAccessAsync(Guid userId, CancellationToken ct);

    /// <summary>De los orígenes con novedades suyas, los que todavía puede ver.</summary>
    Task<IReadOnlyCollection<Guid>> ListVisibleOriginsAsync(Guid userId, IReadOnlyCollection<Guid> originIds, CancellationToken ct);

    /// <summary>El enlace de cada novedad de una página, por su id. La que ya no tiene destino no figura.</summary>
    Task<IReadOnlyDictionary<Guid, string>> ListLinksAsync(Guid userId, IReadOnlyCollection<NoticeEntryRow> entries, CancellationToken ct);
}

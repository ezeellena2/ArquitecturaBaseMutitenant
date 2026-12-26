using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>
/// Puerto neutral por el que un canal de atención consulta definiciones estructuradas publicadas y su oferta dinámica para un
/// destinatario, sin acoplarse al módulo que las administra.
/// </summary>
public interface IStructuredFormSource
{
    Task<bool> IsAvailableAsync(CancellationToken ct);

    Task<PagedResult<StructuredFormChoice>> ListSendableAsync(StructuredRecipient recipient, PagedRequest page, CancellationToken ct);

    /// <summary>Metadatos para el editor de casos. No requiere acceso a respuestas ni un destinatario de prueba.</summary>
    Task<PagedResult<StructuredOfferFormOption>> ListOfferFormOptionsAsync(PagedRequest page, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(PagedResult.Empty<StructuredOfferFormOption>(page));
    }

    /// <summary>Versiones ofrecibles por un agente. La fuente sin implementación devuelve una lista vacía.</summary>
    Task<IReadOnlyList<StructuredFormOfferCandidate>> ListOfferCandidatesAsync(StructuredRecipient recipient, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<StructuredFormOfferCandidate>>([]);
    }

    /// <summary>Versiones ofrecibles en una prueba de esa bandeja, sin perfil del destinatario ni datos de respuestas.</summary>
    Task<IReadOnlyList<StructuredFormOfferCandidate>> ListPreviewOfferCandidatesAsync(StructuredConversationInbox inbox, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<StructuredFormOfferCandidate>>([]);

    /// <summary>
    /// El único formulario «Solo en la app» que nombra <paramref name="requestedName"/> y que esa persona puede cargar (decisión 302);
    /// <c>null</c> con ninguno, con varios o si no lo puede cargar.
    /// </summary>
    Task<StructuredAppOnlyForm?> FindAppOnlyAsync(StructuredRecipient recipient, string requestedName, CancellationToken ct) =>
        Task.FromResult<StructuredAppOnlyForm?>(null);

    /// <summary>
    /// Si esa persona todavía puede cargar ese formulario «Solo en la app». Se lee de la base, sin caché: la pide el envío, justo antes
    /// de entregar el enlace.
    /// </summary>
    Task<bool> CanLoadAppOnlyAsync(StructuredRecipient recipient, Guid definitionId, CancellationToken ct) => Task.FromResult(false);

    /// <summary>Las versiones de sugerencias que todavía se pueden mandar, sin leer preguntas ni valores.</summary>
    Task<IReadOnlyList<Guid>> ListAvailableSuggestionVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    Task<bool> HasReplacementSuggestionVersionAsync(Guid definitionId, Guid versionId, StructuredRecipientKind recipientKind, CancellationToken ct) =>
        Task.FromResult(false);

    Task<StructuredSendableForm?> FindSendableAsync(StructuredRecipient recipient, Guid definitionId, Guid versionId, CancellationToken ct);

    /// <summary>Resuelve una versión todavía activa desde un trabajo de la organización, sin acceso de usuario.</summary>
    Task<StructuredSendableForm?> FindSendableByVersionAsync(StructuredRecipient recipient, Guid versionId, CancellationToken ct) =>
        Task.FromResult<StructuredSendableForm?>(null);

    /// <summary>
    /// De las versiones pedidas, las que ya no se usan y el canal puede retirar (E17): las reemplazadas, la de una publicación
    /// fallida y todas las de una definición dada de baja o borrada; nunca la activa ni nada de una definición con una publicación
    /// abierta. Se lee fuera de toda transacción.
    /// </summary>
    Task<IReadOnlyList<Guid>> FilterRetiredAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);

    /// <summary>
    /// Las versiones de una definición que ya no se usan, con la misma regla que <see cref="FilterRetiredAsync"/>, también las de una
    /// borrada. Mira hasta <paramref name="limit"/> versiones desde <paramref name="after"/>. Se lee fuera de toda transacción.
    /// </summary>
    Task<StructuredRetiredVersions> ListRetiredVersionsAsync(Guid definitionId, Guid? after, int limit, CancellationToken ct);
}

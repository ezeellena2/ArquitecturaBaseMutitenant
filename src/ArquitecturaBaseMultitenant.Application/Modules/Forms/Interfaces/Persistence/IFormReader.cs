using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Identidad y versión de la misma fila que aporta el nombre a la asignación de carpetas.</summary>
public sealed record FormActionReferenceRow(Guid Id, string Name, uint Version)
{
    public override string ToString() => nameof(FormActionReferenceRow);
}

/// <summary>Consultas proyectadas de formularios de la organización activa (E14, B3).</summary>
public interface IFormReader
{
    /// <summary>
    /// El listado «Formularios», con la cantidad de respuestas y la última de cada uno (E15, B10) en la misma consulta paginada: quien
    /// lo pide sin <c>formrecords.read</c> los descarta.
    /// </summary>
    Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct);

    /// <summary>Los formularios publicados, con el nombre de su versión activa y sus respuestas, paginados (E15, B10, <c>overview</c>).</summary>
    Task<PagedResult<FormOverviewResponse>> ListOverviewAsync(ListFormOverviewRequest request, CancellationToken ct);

    Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct);

    Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct);

    /// <summary>El nombre de cada formulario no borrado de la organización, en una sola consulta; el que no existe no viene.</summary>
    Task<IReadOnlyDictionary<Guid, string>> ListNamesAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct);

    /// <summary>Formularios vigentes de la organización, en una sola consulta para todo el lote.</summary>
    Task<IReadOnlyDictionary<Guid, FormActionReferenceRow>> ListActionReferencesAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, FormActionReferenceRow>>(new Dictionary<Guid, FormActionReferenceRow>());

    Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct);

    Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct);

    Task<IReadOnlySet<Guid>> ListPublishedFieldIdsAsync(Guid formId, CancellationToken ct);

    /// <summary>Todas las versiones selladas del formulario, para preguntarle al canal por sus envíos abiertos antes de borrarlo (E17).</summary>
    Task<IReadOnlyList<Guid>> ListVersionIdsAsync(Guid formId, CancellationToken ct);

    /// <summary>
    /// Las versiones selladas de los formularios pedidos, en una sola consulta, para sumar por formulario lo que dice el canal (E17,
    /// B12): los envíos abiertos y el retiro. Las de un formulario borrado, ajeno o inexistente no aparecen.
    /// </summary>
    Task<IReadOnlyList<FormVersionOfFormRow>> ListVersionsOfFormsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct);

    /// <summary>
    /// De las versiones pedidas que son de la organización activa, lo que dice si cada una se sigue usando (E17, B7), en una sola
    /// consulta. Lee también las de un formulario borrado; un id ajeno o inexistente no aparece.
    /// </summary>
    Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct);

    /// <summary>
    /// Lo mismo de hasta <paramref name="limit"/> versiones de un formulario, también si está borrado, por id desde <paramref name="after"/>.
    /// </summary>
    Task<IReadOnlyList<FormVersionUsageRow>> ListVersionUsagesAsync(Guid formId, Guid? after, int limit, CancellationToken ct);

    /// <summary>
    /// Cuántos formularios distintos usan cada catálogo (en su borrador o en su versión activa, E14, §5). Los usos de esta lectura y de
    /// las de abajo no cuentan un formulario borrado (E17), y sí uno dado de baja.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct);

    /// <summary>Si el lector no distingue las publicaciones, la propuesta exige revisión en pantalla.</summary>
    Task<bool> IsCatalogPublishedAsync(Guid catalogId, CancellationToken ct) => Task.FromResult(true);

    /// <summary>Los formularios que usan <paramref name="catalogId"/> en su borrador o en su versión activa, paginados (E14, §5).</summary>
    Task<PagedResult<FormCatalogUsedByRow>> ListUsingCatalogAsync(Guid catalogId, CatalogUsedByRequest request, CancellationToken ct);

    /// <summary>
    /// Las preguntas de borrador o de versión activa cuya presentación propia usa campos de <paramref name="catalogId"/> (E14, T22) y,
    /// primero y con <see cref="FormCatalogFieldUsageRow.ByFilter"/>, las que los usan en un filtro por destinatario (E16), acotadas
    /// por campo y por cada uso.
    /// </summary>
    Task<IReadOnlyList<FormCatalogFieldUsageRow>> ListCatalogFieldUsagesAsync(Guid catalogId,
        IReadOnlyCollection<Guid>? fieldIds = null, int maxPerField = FormCatalogLimits.MaxFieldUsages,
        CancellationToken ct = default);

    /// <summary>De <paramref name="itemIds"/>, las opciones de <paramref name="catalogId"/> que eligió alguna respuesta guardada (E14, 129).</summary>
    Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByRecordsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>
    /// De <paramref name="itemIds"/>, las opciones de <paramref name="catalogId"/> que nombra un filtro fijo de una pregunta del borrador
    /// o de la versión activa de un formulario (E16, 129): el de un campo que toma sus valores de ese catálogo.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByFiltersAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct);

    /// <summary>Existe la definición de formulario en la organización activa (E14, B5).</summary>
    Task<bool> ExistsAsync(Guid formId, CancellationToken ct);

    /// <summary>Contexto de solo lectura para <c>publication-checks</c> (E14, §6.3 y B5).</summary>
    Task<FormPublicationCheckContextRow?> FindPublicationCheckContextAsync(Guid formId, CancellationToken ct);

    /// <summary>Detalle persistido de una publicación puntual del formulario (E14, B5).</summary>
    Task<FormStoredPublicationRow?> FindPublicationAsync(Guid formId, Guid publicationId, CancellationToken ct);

    /// <summary>Las publicaciones fallidas más recientes de la organización activa para la campana (E14, B5).</summary>
    Task<IReadOnlyList<FormFailedPublicationRow>> ListFailedPublicationsAsync(int limit, CancellationToken ct);

    /// <summary>La versión sellada <paramref name="versionId"/> de <paramref name="formId"/> si quedó publicada (E14, B7).</summary>
    Task<FormStoredPublishedVersionRow?> FindPublishedVersionAsync(Guid formId, Guid versionId, CancellationToken ct);

    /// <summary>
    /// Las versiones activas de los formularios disponibles de la organización dirigidas a <paramref name="audiences"/>, paginadas y
    /// filtradas por nombre (E14, B8). Pasan por el filtro de disponibilidad (E17, B2, <c>FormAvailabilityPolicy</c>): ni un dado de
    /// baja ni un borrado.
    /// </summary>
    Task<PagedResult<FormStoredPublishedVersionRow>> ListActiveVersionsForAudienceAsync(
        IReadOnlyCollection<Domain.Forms.FormAudience> audiences, PagedRequest page, CancellationToken ct);

    /// <summary>Los formularios disponibles que se completan solo en la app, con su nombre y hasta <paramref name="take"/>; con <paramref name="formId"/>, solo ese.</summary>
    Task<IReadOnlyList<FormAppOnlyNameRow>> ListAppOnlyNamesAsync(
        IReadOnlyCollection<Domain.Forms.FormAudience> audiences, Guid? formId, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<FormAppOnlyNameRow>>([]);

    Task<IReadOnlyList<FormStoredPublishedVersionRow>> ListOfferCandidateVersionsAsync(
        IReadOnlyCollection<Domain.Forms.FormAudience> audiences, FormOfferCandidateCursor? after, int take, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<FormStoredPublishedVersionRow>>([]);

    /// <summary>Versiones activas con lectura. Incluye publicaciones sólo para la aplicación.</summary>
    Task<IReadOnlyList<FormDocumentCandidateRow>> ListDocumentCandidateVersionsAsync(
        IReadOnlyCollection<Domain.Forms.FormAudience> audiences, FormOfferCandidateCursor? after, int take, CancellationToken ct,
        Guid? definitionId = null) =>
        Task.FromResult<IReadOnlyList<FormDocumentCandidateRow>>([]);

    Task<PagedResult<FormOfferOptionRow>> ListOfferFormOptionsAsync(PagedRequest page, CancellationToken ct) =>
        Task.FromResult(PagedResult.Empty<FormOfferOptionRow>(page));

    Task<IReadOnlyList<Guid>> ListAvailableSuggestionVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Guid>>([]);

    Task<bool> ExistsReplacementSuggestionVersionAsync(Guid definitionId, Guid versionId, IReadOnlyCollection<Domain.Forms.FormAudience> audiences,
        CancellationToken ct) => Task.FromResult(false);

    /// <summary>
    /// La versión <paramref name="versionId"/> de <paramref name="formId"/> si sigue siendo la activa, admite
    /// <paramref name="audiences"/> y el formulario pasa el filtro de disponibilidad (E14, B8, y E17, B2).
    /// </summary>
    Task<FormStoredPublishedVersionRow?> FindActiveVersionForAudienceAsync(
        Guid? formId, Guid versionId, IReadOnlyCollection<Domain.Forms.FormAudience> audiences, CancellationToken ct);

    /// <summary>La respuesta ya capturada con <paramref name="sourceKey"/> en la organización activa, sin seguimiento (E14, B9).</summary>
    Task<FormStoredRecordSnapshotRow?> FindRecordBySourceKeyAsync(string sourceKey, CancellationToken ct);

    /// <summary>Las respuestas pedidas en la organización activa, con sus valores y la versión sellada, en lote sin N+1 (E14, B10).</summary>
    Task<IReadOnlyList<FormStoredRecordSnapshotRow>> ListRecordsByIdsAsync(IReadOnlyCollection<Guid> recordIds, CancellationToken ct);

    /// <summary>Los nombres actuales de los catálogos pedidos en la organización activa, en una sola consulta (E14, §5 y B9/B10).</summary>
    Task<IReadOnlyDictionary<Guid, string>> ListCatalogNamesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct);
}

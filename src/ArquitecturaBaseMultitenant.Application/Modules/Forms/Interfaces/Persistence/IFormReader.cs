using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Consultas proyectadas de formularios de la organización activa (E14, B3).</summary>
public interface IFormReader
{
    Task<PagedResult<FormSummaryResponse>> ListAsync(ListFormsRequest request, CancellationToken ct);

    Task<FormFilterCountsResponse> CountFiltersAsync(CancellationToken ct);

    Task<FormStoredDetailRow?> FindAsync(Guid formId, CancellationToken ct);

    Task<bool> PrefixExistsAsync(string prefix, Guid? excludedFormId, CancellationToken ct);

    Task<IReadOnlySet<string>> ListPrefixesAsync(CancellationToken ct);

    Task<IReadOnlySet<Guid>> ListPublishedFieldIdsAsync(Guid formId, CancellationToken ct);

    /// <summary>Cuántos formularios distintos usan cada catálogo (en su borrador o en su versión activa, E14, §5).</summary>
    Task<IReadOnlyDictionary<Guid, int>> ListCatalogUsageCountsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct);

    /// <summary>Los formularios que usan <paramref name="catalogId"/> en su borrador o en su versión activa, paginados (E14, §5).</summary>
    Task<PagedResult<FormCatalogUsedByRow>> ListUsingCatalogAsync(Guid catalogId, CatalogUsedByRequest request, CancellationToken ct);

    /// <summary>Las preguntas de borrador o de versión activa cuya presentación propia usa campos de <paramref name="catalogId"/>, acotadas por campo (E14, T22).</summary>
    Task<IReadOnlyList<FormCatalogFieldUsageRow>> ListCatalogFieldUsagesAsync(Guid catalogId,
        IReadOnlyCollection<Guid>? fieldIds = null, int maxPerField = FormCatalogLimits.MaxFieldUsages,
        CancellationToken ct = default);

    /// <summary>De <paramref name="itemIds"/>, las opciones de <paramref name="catalogId"/> que eligió alguna respuesta guardada (E14, 129).</summary>
    Task<IReadOnlyList<Guid>> ListCatalogItemsUsedByRecordsAsync(Guid catalogId, IReadOnlyCollection<Guid> itemIds, CancellationToken ct);
}

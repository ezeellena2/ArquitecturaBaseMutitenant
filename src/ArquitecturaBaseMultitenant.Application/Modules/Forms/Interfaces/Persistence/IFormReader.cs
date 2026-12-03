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
}

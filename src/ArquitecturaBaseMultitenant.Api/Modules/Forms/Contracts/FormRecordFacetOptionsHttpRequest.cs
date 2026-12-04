namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Opciones paginadas y buscables adentro de una dimensión de faceta de respuestas (E15, precisión 7).</summary>
public sealed record FormRecordFacetOptionsHttpRequest(
    FormRecordFiltersHttpRequest? Filters,
    string? Dimension,
    string? Search,
    int? Page,
    int? PageSize)
{
    public override string ToString() => nameof(FormRecordFacetOptionsHttpRequest);
}

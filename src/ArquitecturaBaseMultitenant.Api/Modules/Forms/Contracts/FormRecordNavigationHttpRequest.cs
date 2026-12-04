namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Posición y respuestas vecinas anterior y siguiente bajo los filtros y el orden activos de la planilla (E15, precisión 4).</summary>
public sealed record FormRecordNavigationHttpRequest(
    FormRecordFiltersHttpRequest? Filters,
    string? Sort,
    Guid? SortFieldId,
    Guid? SortCatalogFieldId)
{
    public override string ToString() => nameof(FormRecordNavigationHttpRequest);
}

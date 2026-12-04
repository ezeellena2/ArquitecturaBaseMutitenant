namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Búsqueda paginada de la planilla de respuestas (E15, decisión 264): <c>sort</c> es <c>number</c>, <c>submittedAtUtc</c>,
/// <c>respondentKind</c>, <c>channel</c>, <c>field</c> (con <c>sortFieldId</c>) o <c>catalogField</c> (con los dos ids), con <c>-</c> delante el otro sentido.
/// </summary>
public sealed record SearchFormRecordsHttpRequest(
    FormRecordFiltersHttpRequest? Filters,
    int? Page,
    int? PageSize,
    string? Sort,
    Guid? SortFieldId,
    Guid? SortCatalogFieldId)
{
    public override string ToString() => nameof(SearchFormRecordsHttpRequest);
}

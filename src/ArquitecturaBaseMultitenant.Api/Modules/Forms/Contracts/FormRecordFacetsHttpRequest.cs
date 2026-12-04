namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Lectura de facetas visibles de respuestas (<c>company</c>, <c>respondent</c>, <c>version</c>, <c>received</c> o <c>field:&lt;id&gt;</c>, E15).
/// </summary>
public sealed record FormRecordFacetsHttpRequest(
    FormRecordFiltersHttpRequest? Filters,
    IReadOnlyList<string>? Dimensions)
{
    public override string ToString() => nameof(FormRecordFacetsHttpRequest);
}

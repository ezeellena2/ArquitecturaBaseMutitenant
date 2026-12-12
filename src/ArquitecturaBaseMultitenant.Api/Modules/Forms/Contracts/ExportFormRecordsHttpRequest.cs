using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Exportación de hasta 10.000 respuestas filtradas y ordenadas a Excel (E15).</summary>
public sealed record ExportFormRecordsHttpRequest(
    FormRecordFiltersHttpRequest? Filters,
    string? Sort,
    Guid? SortFieldId,
    Guid? SortCatalogFieldId,
    FormRecordExportColumns? Columns,
    IReadOnlyList<string>? VisibleKeys,
    string? RowsPer = null)
{
    public bool? IncludeVoided { get; init; }

    public override string ToString() => nameof(ExportFormRecordsHttpRequest);
}

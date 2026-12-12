using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// El Excel de las respuestas (E15, B8): los filtros y el orden de la planilla, y qué columnas van. Con <see cref="Columns"/>
/// <c>Visible</c>, <see cref="VisibleKeys"/> son las claves de «Columnas» que se ven (<c>submittedAtUtc</c>, <c>respondent</c>,
/// <c>channel</c>, <c>companies</c>, <c>field:&lt;id&gt;</c> y <c>field:&lt;id&gt;:&lt;clave&gt;</c>); una que el formulario no tiene
/// no suma nada. N° va siempre, y «Es cliente», si alguna respuesta exportada es de un cliente, como en la planilla (206).
/// </summary>
public sealed record ExportFormRecordsRequest(
    FormRecordFiltersInput? Filters,
    string? Sort,
    Guid? SortFieldId,
    Guid? SortCatalogFieldId,
    FormRecordExportColumns? Columns,
    IReadOnlyList<string>? VisibleKeys,
    string? RowsPer = null)
{
    public const string ItemRows = "item";
    public const string RecordRows = "record";

    public bool IncludeVoided { get; init; }

    /// <summary>La planilla que se exporta: sus filtros y su orden se validan y se deciden como los de la planilla.</summary>
    public SearchFormRecordsRequest Sheet => new()
    {
        Sort = Sort,
        SortFieldId = SortFieldId,
        SortCatalogFieldId = SortCatalogFieldId,
        Filters = Filters,
    };

    public override string ToString() => nameof(ExportFormRecordsRequest);
}

/// <summary>El Excel para descargar, con su nombre: <c>&lt;formulario&gt;-&lt;aaaa-mm-dd&gt;.xlsx</c> en la zona de quien exporta.</summary>
public sealed record FormRecordFileResponse(Stream Content, string MediaType, string FileName) : IGeneratedFileResponse
{
    public override string ToString() => nameof(FormRecordFileResponse);
}

/// <summary>Una respuesta de la exportación, en el orden de la planilla, con quién la cargó: así se sabe antes si va «Es cliente».</summary>
public sealed record FormRecordExportIdRow(Guid Id, FormRespondentKind RespondentKind, int ItemCount = 0)
{
    public override string ToString() => nameof(FormRecordExportIdRow);
}

/// <summary>Un lote de hasta 1.000 respuestas de la exportación, con sus valores y metadatos de archivos.</summary>
public sealed record FormRecordExportBatchResponse(IReadOnlyList<FormRecordPageRow> Rows, IReadOnlyList<FormRecordValueRow> Values)
{
    public IReadOnlyList<FormRecordFileRow> Files { get; init; } = [];
    public IReadOnlyList<FormRecordRowValueRow> ItemValues { get; init; } = [];

    public override string ToString() => nameof(FormRecordExportBatchResponse);
}

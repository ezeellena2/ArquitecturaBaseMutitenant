using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// El listado «Formularios» (E14, §5): orden estable por nombre, cantidad de preguntas, estado o último cambio (264) y, con
/// <c>formrecords.read</c>, por las respuestas (E15, <see cref="FormListSortFields"/>).
/// </summary>
public sealed record ListFormsRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields =
        ["name", "questionCount", "status", "updatedAtUtc", FormListSortFields.AppOnly, FormListSortFields.Pending, .. FormListSortFields.Records];

    public FormStatusFilter? Status { get; init; }
    public Guid? FolderId { get; init; }
    public bool WithoutFolder { get; init; }
    [JsonIgnore]
    public FormApprovalViewer? ApprovalViewer { get; init; }
}

/// <summary>
/// <c>GET /api/organization/forms/overview</c> (E15, 79): los formularios publicados para quien ve respuestas sin <c>forms.read</c>,
/// por el nombre de su versión activa o por las respuestas.
/// </summary>
public sealed record ListFormOverviewRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields = ["name", FormListSortFields.AppOnly, FormListSortFields.Pending, .. FormListSortFields.Records];

    /// <summary>Los activos (<c>null</c> o <see cref="FormOverviewStatusFilter.Active"/>) o los dados de baja (E17).</summary>
    public FormOverviewStatusFilter? Status { get; init; }
    public Guid? FolderId { get; init; }
    public bool WithoutFolder { get; init; }
    [JsonIgnore]
    public FormApprovalViewer? ApprovalViewer { get; init; }
}

/// <summary>
/// Los órdenes de la lista que salen de las respuestas (E15, 264 y precisión 3): la cantidad, el número de la última y cuándo llegó.
/// Un formulario sin respuestas va al final en los dos sentidos, y sin <c>formrecords.read</c> estos órdenes no se aplican.
/// </summary>
public static class FormListSortFields
{
    public const string RecordCount = "recordCount";
    public const string LastRecordNumber = "lastRecordNumber";
    public const string LastRecordAtUtc = "lastRecordAtUtc";
    public const string AppOnly = "appOnly";
    public const string Pending = "pending";

    public static readonly IReadOnlyCollection<string> Records = [RecordCount, LastRecordNumber, LastRecordAtUtc];

    public static bool IsRecordSort(SortDescriptor? sort) =>
        sort is not null && Records.Contains(sort.Field, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Crear un formulario con su primer borrador; sin <see cref="Prefix"/>, el servidor propone uno libre (E14, K1).</summary>
public sealed record CreateFormRequest(string? Name, string? Prefix, FormAudience? Audience, string? SubmitLabel,
    IReadOnlyList<FormQuestionInput>? Questions, IReadOnlyList<FormSectionTitleInput>? Titles)
{
    public FormReading? Reading { get; init; }
    public override string ToString() => nameof(CreateFormRequest);
}

/// <summary>Guardar el borrador de un formulario con concurrencia optimista (E14, §5).</summary>
public sealed record UpdateFormDraftRequest(Guid FormId, string? Name, string? Prefix, FormAudience? Audience, string? SubmitLabel,
    IReadOnlyList<FormQuestionInput>? Questions, IReadOnlyList<FormSectionTitleInput>? Titles, uint? Version, bool? AppOnly = null)
{
    public string? OfferWhen { get; init; }
    public bool ReadingSupplied { get; init; }
    public FormReading? Reading { get; init; }
    public bool? AutoLoad { get; init; }

    public override string ToString() => nameof(UpdateFormDraftRequest);
}

/// <summary>
/// Una pregunta recibida al crear o guardar un borrador; una nueva llega con <see cref="FieldId"/> en <c>null</c>.
/// <see cref="RecipientFilters"/> son los filtros de una pregunta «De un catálogo» (E16); sin ellos, ninguno.
/// </summary>
public sealed record FormQuestionInput(Guid? FieldId, FormQuestionType? Type, string? Label, string? Help, bool? Required,
    int? MaxLength, int? Decimals, int? MinSelections, int? MaxSelections, Guid? CatalogId,
    FormCatalogPresentationDetail? Presentation, IReadOnlyList<FormChoiceInput>? Options,
    IReadOnlyList<FormRecipientFilterInput>? RecipientFilters = null,
    FormPhotoSource? PhotoSource = null, int? MinFiles = null, int? MaxFiles = null,
    IReadOnlyList<FormLogicConditionInput>? VisibleIf = null, FormCalculationInput? Calculation = null,
    FormRowsInput? Rows = null, Guid? RowsOf = null, Guid? ClientFieldId = null)
{
    public override string ToString() => nameof(FormQuestionInput);
}

/// <summary>Una opción propia recibida al crear o guardar un borrador; una nueva llega con <see cref="ChoiceId"/> en <c>null</c>.</summary>
public sealed record FormChoiceInput(Guid? ChoiceId, string? Label, Guid? ClientChoiceId = null)
{
    public override string ToString() => nameof(FormChoiceInput);
}

/// <summary>Un título de sección recibido al crear o guardar un borrador; uno nuevo llega con <see cref="TitleId"/> en <c>null</c>.</summary>
public sealed record FormSectionTitleInput(Guid? TitleId, string? Text, int? Start)
{
    public override string ToString() => nameof(FormSectionTitleInput);
}

/// <summary>
/// Iniciar una publicación con el <see cref="ContentHash"/> comprobado en el diálogo (E14, T8). <see cref="Reactivate"/> es <c>true</c>
/// si quien publica sabe que reactiva uno dado de baja (el chequeo dijo <c>reactivates</c>); ausente vale <c>false</c>, y si no coincide
/// con la baja, <c>General.ConcurrencyConflict</c> (revisión de la E17).
/// </summary>
public sealed record CreateFormPublicationRequest(Guid FormId, string? ContentHash, bool? Reactivate);

/// <summary>Resolver manualmente una publicación en <c>NeedsReview</c> («Salió» o «No salió», E14, decisión 175).</summary>
public sealed record ResolveFormPublicationRequest(Guid FormId, Guid PublicationId, FormPublicationResolutionOutcome? Outcome);

/// <summary>Borrar un formulario (E17) con la <see cref="Version"/> del borrador que se leyó: otra da <c>General.ConcurrencyConflict</c>.</summary>
public sealed record DeleteFormRequest(Guid FormId, uint? Version);

/// <summary>Copiar un formulario (E17) con el nombre y el prefijo de la copia, que se pueden cambiar sobre los propuestos.</summary>
public sealed record CopyFormRequest(Guid FormId, string? Name, string? Prefix)
{
    public override string ToString() => nameof(CopyFormRequest);
}

/// <summary>El listado paginado «Lo usan» de un catálogo (E14, §5): orden por <c>name</c>.</summary>
public sealed record CatalogUsedByRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields = ["name"];
}

/// <summary>Un formulario que usa el catálogo, en <c>GET /api/organization/forms/catalogs/{id}/used-by</c> (E14, §5).</summary>
public sealed record FormCatalogUsedByRow(Guid FormId, string Name)
{
    public override string ToString() => nameof(FormCatalogUsedByRow);
}

using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Filtros privados de la planilla de respuestas sin validar (E15, §Contrato): viajan solo en el cuerpo y nunca se vuelcan en
/// <see cref="ToString"/> ni en los logs. <see cref="Companies"/> admite ids de empresa o <c>"none"</c> («Sin empresa»).
/// </summary>
public sealed record FormRecordFiltersInput(
    string? Search,
    IReadOnlyList<string>? Companies,
    IReadOnlyList<FormRecordRespondentInput>? Respondents,
    IReadOnlyList<int>? Versions,
    FormRecordReceivedInput? Received,
    IReadOnlyList<FormRecordConditionInput?>? Conditions)
{
    public const string WithoutCompany = "none";

    public IReadOnlyList<string>? Channel { get; init; }
    public IReadOnlyList<FormRecordState>? State { get; init; }
    public bool? UnresolvedActions { get; init; }

    public override string ToString() => nameof(FormRecordFiltersInput);
}

/// <summary>Una persona elegida en «Cargó»: la cuenta de un miembro o el contacto de un cliente (E15, precisión 6).</summary>
public sealed record FormRecordRespondentInput(FormRespondentKind? Kind, Guid? Id)
{
    public override string ToString() => nameof(FormRecordRespondentInput);
}

/// <summary>Rango de recepción: un <see cref="Preset"/> en la zona de quien mira o <c>fromUtc</c>/<c>toUtc</c> con fin exclusivo (precisión 8).</summary>
public sealed record FormRecordReceivedInput(FormRecordReceivedPreset? Preset, DateTime? FromUtc, DateTime? ToUtc)
{
    public override string ToString() => nameof(FormRecordReceivedInput);
}

/// <summary>
/// Búsqueda paginada de la planilla (<c>POST /api/organization/forms/{id}/records/search</c>, E15, decisión 264): <c>sort</c> es
/// <c>number</c>, <c>submittedAtUtc</c>, <c>respondentKind</c>, <c>channel</c>, <c>field</c> (con <see cref="SortFieldId"/>) o
/// <c>catalogField</c> (con los dos ids), y con <c>-</c> adelante va al revés; sin orden, <c>-submittedAtUtc</c>.
/// </summary>
public sealed record SearchFormRecordsRequest : PagedRequest
{
    public static readonly IReadOnlyCollection<string> SortableFields =
        [FormRecordSortFields.Number, FormRecordSortFields.SubmittedAtUtc, FormRecordSortFields.RespondentKind,
            FormRecordSortFields.Channel, FormRecordSortFields.Field, FormRecordSortFields.CatalogField,
            FormRecordSortFields.State, FormRecordSortFields.Corrected, FormRecordSortFields.UnresolvedActions];

    public FormRecordFiltersInput? Filters { get; init; }

    public Guid? SortFieldId { get; init; }

    public Guid? SortCatalogFieldId { get; init; }

    public override string ToString() => nameof(SearchFormRecordsRequest);
}

/// <summary>Los nombres de <c>sort</c> de la planilla, la navegación y el Excel (E15, decisión 264).</summary>
public static class FormRecordSortFields
{
    public const string Number = "number";
    public const string SubmittedAtUtc = "submittedAtUtc";
    public const string RespondentKind = "respondentKind";
    public const string Channel = "channel";
    public const string Field = "field";
    public const string CatalogField = "catalogField";
    public const string State = "state";
    public const string Corrected = "corrected";
    public const string UnresolvedActions = "unresolvedActions";
}

/// <summary>Por qué ordena la planilla, ya decidido contra las columnas (E15, decisión 264).</summary>
public enum FormRecordSortKey
{
    Number,
    SubmittedAtUtc,
    RespondentKind,
    Channel,
    Field,
    CatalogField,
    State,
    Corrected,
    UnresolvedActions,
}

/// <summary>Con qué tipo se compara una pregunta o un dato sellado al ordenar: un número como número (decisión 264).</summary>
public enum FormRecordSortValueType
{
    Text,
    Number,
    Date,
    Bool,
}

/// <summary>El orden decidido de la planilla; con el mismo valor sigue <c>-submittedAtUtc</c> y después <c>Id</c>.</summary>
public sealed record FormRecordSort(
    FormRecordSortKey Key,
    bool Descending,
    Guid? FieldId = null,
    Guid? CatalogFieldId = null,
    FormRecordSortValueType ValueType = FormRecordSortValueType.Text)
{
    public static FormRecordSort Default { get; } = new(FormRecordSortKey.SubmittedAtUtc, Descending: true);

    public override string ToString() => nameof(FormRecordSort);
}

/// <summary>Una condición validada con las versiones fijas del pedido en que existía su pregunta, para <c>notAsked</c> (E15, B4).</summary>
public sealed record FormRecordConditionFilter(FormRecordCondition Condition, IReadOnlySet<Guid> AskedInVersionIds)
{
    public Guid? RowsOf { get; init; }

    public override string ToString() => nameof(FormRecordConditionFilter);
}

/// <summary>
/// La búsqueda libre de la planilla (E15, B4 y B12): el texto y las preguntas «Texto largo» de las versiones fijas del pedido, las
/// únicas donde busca. Con ellas la lectura entra por <c>(TenantId, FieldId)</c> y nunca recorre las respuestas de toda la organización.
/// </summary>
public sealed record FormRecordSearch(string Text, IReadOnlySet<Guid> FieldIds)
{
    public IReadOnlySet<Guid> ItemFieldIds { get; init; } = new HashSet<Guid>();

    public override string ToString() => nameof(FormRecordSearch);
}

public enum FormRecordReadScope
{
    Organization,
    Own,
}

/// <summary>
/// Los filtros y el orden ya decididos por <c>FormRecordFiltersPolicy</c> contra el esquema fijo del pedido (E15, B4): la única
/// entrada de <c>FormRecordQueryFilters</c>, que usan la planilla, los conteos, la navegación, el Excel y el tablero.
/// <see cref="VersionIds"/> son las versiones fijas del pedido; <see cref="FilterVersionIds"/>, las elegidas en «Versión».
/// </summary>
public sealed record FormRecordQuery(
    Guid DefinitionId,
    IReadOnlySet<Guid> VersionIds,
    FormRecordSearch? Search,
    IReadOnlySet<Guid>? FilterVersionIds,
    IReadOnlySet<Guid> CompanyIds,
    bool WithoutCompany,
    IReadOnlySet<Guid> MemberIds,
    IReadOnlySet<Guid> ContactIds,
    DateTime? FromUtc,
    DateTime? ToUtc,
    IReadOnlyList<FormRecordConditionFilter> Conditions,
    FormRecordSort Sort)
{
    public Guid? OwnRespondentUserId { get; init; }

    public IReadOnlyList<string> Channels { get; init; } = [];
    public IReadOnlyList<FormRecordState> States { get; init; } = [];
    public bool? UnresolvedActions { get; init; }
    public bool IncludeVoided { get; init; }

    public bool FiltersCompanies => CompanyIds.Count > 0 || WithoutCompany;

    public bool FiltersRespondents => MemberIds.Count > 0 || ContactIds.Count > 0;

    public override string ToString() => nameof(FormRecordQuery);
}

/// <summary>Una respuesta de una página de la planilla, sin nombres ni valores (E15, B4).</summary>
public sealed record FormRecordPageRow
{
    public required Guid Id { get; init; }
    public required Guid VersionId { get; init; }
    public required int Number { get; init; }
    public required DateTime SubmittedAtUtc { get; init; }
    public required string Channel { get; init; }
    public required FormRespondentKind RespondentKind { get; init; }
    public Guid? RespondentUserId { get; init; }
    public Guid? RespondentContactId { get; init; }
    public IReadOnlyList<Guid> CompanyIds { get; init; } = [];

    public Guid[] HiddenFieldIds { get; init; } = [];
    public FormRecordState State { get; init; }
    public bool Corrected { get; init; }
    public bool HasPdf { get; init; }
    public bool HasUnresolvedActions { get; init; }

    /// <summary>La cuenta del empleado o el contacto del cliente, según <see cref="RespondentKind"/> (precisión 6).</summary>
    public Guid? RespondentId => RespondentKind == FormRespondentKind.Member ? RespondentUserId : RespondentContactId;

    public override string ToString() => nameof(FormRecordPageRow);
}

/// <summary>
/// Los nombres de quienes cargaron las respuestas de una página, leídos de una vez (E15, B5): <see cref="Accounts"/> por cuenta y
/// <see cref="Contacts"/> por contacto. Quien no está no tiene dato.
/// </summary>
public sealed record FormRecordRespondentNames(IReadOnlyDictionary<Guid, string> Accounts, IReadOnlyDictionary<Guid, string> Contacts)
{
    /// <summary>Quién cargó, con su nombre o <c>null</c> sin dato: el front dice «Persona sin información», o «Cliente» si es un cliente.</summary>
    public FormRecordRespondentResponse Respondent(FormRespondentKind kind, Guid? id) => new(kind, id,
        id is { } known ? (kind == FormRespondentKind.Member ? Accounts : Contacts).GetValueOrDefault(known) : null);

    public override string ToString() => nameof(FormRecordRespondentNames);
}

/// <summary>Una persona cuyo nombre contiene lo buscado en «Cargó»: la cuenta de un empleado o el contacto de un cliente (precisión 7).</summary>
public sealed record FormRecordRespondentMatch(FormRespondentKind Kind, Guid Id, string Name)
{
    public override string ToString() => nameof(FormRecordRespondentMatch);
}

/// <summary>Un valor guardado de una respuesta de la página, con los datos sellados de su opción (E15, precisión 5).</summary>
public sealed record FormRecordValueRow(
    Guid RecordId,
    Guid FieldId,
    short Position,
    FormQuestionType Type,
    string? TextValue,
    decimal? NumberValue,
    DateOnly? DateValue,
    bool? BoolValue,
    Guid? ChoiceId,
    string? ChoiceLabel,
    Guid? CatalogId,
    string? ChoiceCode,
    string? ChoiceDetail,
    string? ChoiceValue,
    string? ChoiceFields,
    string? Currency = null)
{
    public override string ToString() => nameof(FormRecordValueRow);
}

/// <summary>El valor sellado de una pregunta dentro del ítem de una respuesta.</summary>
public sealed record FormRecordRowValueRow(Guid BlockFieldId, short RowPosition, FormRecordValueRow Value)
{
    public override string ToString() => nameof(FormRecordRowValueRow);
}

/// <summary>Los metadatos de un archivo vinculado a una pregunta de una respuesta (E18, B8).</summary>
public sealed record FormRecordFileRow(Guid RecordId, Guid FieldId, short Position, Guid FileId, string FileName,
    string MediaType, long ByteLength, bool HasThumbnail)
{
    public bool IsDocumentOriginal { get; init; }

    internal StructuredRecordFileResponse ToResponse() => new(
        FileId,
        FieldId,
        FileNamePolicy.ForDownload(FileName, MediaType, FileId.ToString("N")),
        FileMediaTypes.Images.Contains(MediaType, StringComparer.Ordinal) ? StructuredRecordFileKind.Image : StructuredRecordFileKind.Document,
        MediaType,
        ByteLength,
        HasThumbnail);

    public override string ToString() => nameof(FormRecordFileRow);
}

/// <summary>Una página de respuestas con los valores y archivos de sus filas, en una consulta por tipo de dato.</summary>
public sealed record FormRecordPageResponse(PagedResult<FormRecordPageRow> Page, IReadOnlyList<FormRecordValueRow> Values)
{
    public IReadOnlyList<FormRecordFileRow> Files { get; init; } = [];

    public override string ToString() => nameof(FormRecordPageResponse);
}

/// <summary>
/// Una respuesta para su detalle (E15, B7): la fila de la planilla, la clave con que la guardó la captura (de ella sale su origen),
/// los títulos de la versión con que se cargó y sus valores.
/// </summary>
public sealed record FormRecordDetailRow(
    FormRecordPageRow Record,
    string SourceKey,
    string? TitlesJson,
    IReadOnlyList<FormRecordValueRow> Values)
{
    public Guid? SupersededBy { get; init; }
    public Guid? PreviousRevisionId { get; init; }
    public FormPreviousApprovalRow? PreviousApproval { get; init; }
    public bool PreviousHasPdf { get; init; }
    public string? CorrectionReason { get; init; }
    public uint Version { get; init; }
    public Guid? CorrectedByUserId { get; init; }
    public DateTime? CorrectedAtUtc { get; init; }
    public Guid? VoidedByUserId { get; init; }
    public DateTime? VoidedAtUtc { get; init; }
    public string? VoidReason { get; init; }
    public FormOwnRejectionResponse? Rejection { get; init; }
    public IReadOnlyList<FormRecordFileRow> Files { get; init; } = [];
    public IReadOnlyList<FormRecordRowValueRow> ItemValues { get; init; } = [];
    public IReadOnlyList<FormRecordChainItemResponse>? Chain { get; init; }
    public Guid? SourceDocumentId { get; init; }
    public IReadOnlyList<FormRecordValueRow>? OriginalValues { get; init; }

    public override string ToString() => nameof(FormRecordDetailRow);
}

public sealed record FormPreviousApprovalRow(Guid? UserId, DateTime AtUtc);

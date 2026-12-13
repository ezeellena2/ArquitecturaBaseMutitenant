using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Columnas de la planilla de respuestas de un formulario (E15, precisión 1): primero las preguntas de la versión activa en su orden,
/// después las retiradas, y tras cada pregunta de catálogo sus subcolumnas selladas (<c>field:&lt;fieldId&gt;:&lt;key&gt;</c>).
/// </summary>
public sealed record FormRecordColumnsResponse(
    string FormName,
    string Prefix,
    int? ActiveVersionNumber,
    IReadOnlyList<FormRecordColumnResponse> Columns,
    IReadOnlyList<int> Versions,
    IReadOnlyList<string> SearchLabels)
{
    public bool CanLoad { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? DeactivatedAtUtc { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Approvals { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? UnresolvedActionCount { get; init; }

    public override string ToString() => nameof(FormRecordColumnsResponse);
}

/// <summary>Una columna dinámica de pregunta o de campo sellado de catálogo en la planilla de respuestas (E15, precisión 1).</summary>
public sealed record FormRecordColumnResponse(
    string Key,
    Guid FieldId,
    string Label,
    FormQuestionType Type,
    bool Retired,
    bool Sortable,
    int? Decimals,
    FormRecordCatalogFieldResponse? CatalogField)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Currency { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormRecordColumnResponse>? Questions { get; init; }

    public override string ToString() => nameof(FormRecordColumnResponse);
}

/// <summary>
/// Metadatos de un campo de catálogo sellado en una pregunta «De un catálogo» (E15, precisiones 1 y 5), con su papel (E16; ausente,
/// <c>Data</c>).
/// </summary>
public sealed record FormRecordCatalogFieldResponse(Guid Id, string Key, string Name, FormCatalogFieldRole Role = FormCatalogFieldRole.Data)
{
    public override string ToString() => nameof(FormRecordCatalogFieldResponse);
}

/// <summary>Una fila paginada de la planilla de respuestas (<c>POST /api/organization/forms/{id}/records/search</c>, E15).</summary>
public sealed record FormRecordRowResponse(
    Guid Id,
    string DisplayNumber,
    int VersionNumber,
    DateTime SubmittedAtUtc,
    string Channel,
    FormRecordRespondentResponse Respondent,
    IReadOnlyList<FormRecordCompanyResponse> Companies,
    IReadOnlyDictionary<Guid, FormRecordValueResponse?> Values)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormRecordState? State { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Corrected { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasPdf { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasUnresolvedActions { get; init; }

    public override string ToString() => nameof(FormRecordRowResponse);
}

/// <summary>Quién cargó la respuesta (E15, precisión 6): <see cref="Name"/> va en <c>null</c> cuando la cuenta ya no tiene información.</summary>
public sealed record FormRecordRespondentResponse(FormRespondentKind Kind, Guid? Id, string? Name)
{
    public override string ToString() => nameof(FormRecordRespondentResponse);
}

/// <summary>Una empresa de la organización asociada al miembro al momento de responder (E15, precisión 6).</summary>
public sealed record FormRecordCompanyResponse(Guid Id, string Name)
{
    public override string ToString() => nameof(FormRecordCompanyResponse);
}

/// <summary>
/// Valor tipado de una pregunta en una respuesta (E15, precisión 5): en <c>values</c>, ausente significa que la pregunta no existía
/// en esa versión y <c>null</c> que quedó «Sin respuesta».
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(FormRecordTextValueResponse), "text")]
[JsonDerivedType(typeof(FormRecordNumberValueResponse), "number")]
[JsonDerivedType(typeof(FormRecordDateValueResponse), "date")]
[JsonDerivedType(typeof(FormRecordBoolValueResponse), "bool")]
[JsonDerivedType(typeof(FormRecordChoicesValueResponse), "choices")]
[JsonDerivedType(typeof(FormRecordFilesValueResponse), "files")]
[JsonDerivedType(typeof(FormRecordHiddenValueResponse), "hidden")]
[JsonDerivedType(typeof(FormRecordMoneyValueResponse), "money")]
[JsonDerivedType(typeof(FormRecordRowsValueResponse), "rows")]
[JsonDerivedType(typeof(FormRecordLocationValueResponse), "location")]
public abstract record FormRecordValueResponse
{
    public override string ToString() => GetType().Name;
}

/// <summary>Valor de texto corto o largo de una respuesta.</summary>
public sealed record FormRecordTextValueResponse(string Text) : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordTextValueResponse);
}

/// <summary>Valor numérico de una respuesta como texto decimal canónico.</summary>
public sealed record FormRecordNumberValueResponse(string Number) : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordNumberValueResponse);
}

/// <summary>Valor de fecha civil (<c>yyyy-MM-dd</c>) de una respuesta.</summary>
public sealed record FormRecordDateValueResponse(DateOnly Date) : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordDateValueResponse);
}

/// <summary>Valor booleano («Sí o no») de una respuesta.</summary>
public sealed record FormRecordBoolValueResponse(bool Bool) : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordBoolValueResponse);
}

/// <summary>El punto guardado, con precisión en metros cuando la informó el dispositivo.</summary>
public sealed record FormRecordLocationValueResponse(decimal Latitude, decimal Longitude,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? AccuracyMeters) : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordLocationValueResponse);
}

/// <summary>Opciones elegidas en «Elegir una» o «Elegir varias», en el orden en que se eligieron (E15, precisión 5).</summary>
public sealed record FormRecordChoicesValueResponse(IReadOnlyList<FormRecordChoiceResponse> Choices) : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordChoicesValueResponse);
}

/// <summary>Archivos de una pregunta, en el orden de la respuesta.</summary>
public sealed record FormRecordFilesValueResponse(IReadOnlyList<StructuredRecordFileResponse> Files) : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordFilesValueResponse);
}

/// <summary>Una pregunta de la versión que no se mostró al responder.</summary>
public sealed record FormRecordHiddenValueResponse : FormRecordValueResponse;

/// <summary>Resultado monetario sellado, con su monto y código ISO.</summary>
public sealed record FormRecordMoneyValueResponse : FormRecordValueResponse
{
    public FormRecordMoneyValueResponse(Money money)
    {
        ArgumentNullException.ThrowIfNull(money);
        Amount = money.Amount;
        Currency = money.Currency.Value;
    }

    public decimal Amount { get; }
    public string Currency { get; }

    public override string ToString() => nameof(FormRecordMoneyValueResponse);
}

/// <summary>Cantidad de ítems en la planilla y, en el detalle, cada ítem de la versión sellada.</summary>
public sealed record FormRecordRowsValueResponse(int Count,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FormRecordItemResponse>? Rows = null)
    : FormRecordValueResponse
{
    public override string ToString() => nameof(FormRecordRowsValueResponse);
}

/// <summary>Un ítem, con su posición a partir de cero y un valor por pregunta, incluso si es nulo.</summary>
public sealed record FormRecordItemResponse(short Position, IReadOnlyDictionary<Guid, FormRecordValueResponse?> Values)
{
    public override string ToString() => nameof(FormRecordItemResponse);
}

/// <summary>Una opción sellada en una pregunta de selección, con sus datos de catálogo si aplica (E15, precisión 5).</summary>
public sealed record FormRecordChoiceResponse(
    Guid Id,
    string Label,
    string? Code,
    string? Detail,
    string? Value,
    string? CatalogName,
    IReadOnlyList<FormRecordChoiceFieldResponse> Fields)
{
    public override string ToString() => nameof(FormRecordChoiceResponse);
}

/// <summary>
/// Un campo de catálogo sellado junto con la opción elegida (E15, precisión 5): <see cref="Value"/> es el valor canónico y
/// <see cref="Text"/> expone el texto sellado cuando el campo es «De un catálogo». <see cref="Role"/> es su papel (E16; ausente,
/// <c>Data</c>).
/// </summary>
public sealed record FormRecordChoiceFieldResponse(
    string Key,
    string Name,
    FormCatalogFieldType Type,
    JsonElement Value,
    string? Text = null,
    FormCatalogFieldRole Role = FormCatalogFieldRole.Data)
{
    public override string ToString() => nameof(FormRecordChoiceFieldResponse);
}

/// <summary>Conteos y opciones de las dimensiones visibles del filtro de la planilla (E15, precisión 7).</summary>
public sealed record FormRecordFacetsResponse(int Total, IReadOnlyList<FormRecordFacetDimensionResponse> Dimensions)
{
    public override string ToString() => nameof(FormRecordFacetsResponse);
}

/// <summary>Una dimensión de facetas con hasta 20 opciones e indicador <see cref="HasMore"/>.</summary>
public sealed record FormRecordFacetDimensionResponse(
    string Key,
    IReadOnlyList<FormRecordFacetOptionResponse> Options,
    bool HasMore,
    int? Answered = null,
    int? Unanswered = null,
    int? NotAsked = null)
{
    public override string ToString() => nameof(FormRecordFacetDimensionResponse);
}

/// <summary>Una opción elegible dentro de una faceta de respuestas (E15, precisión 7).</summary>
public sealed record FormRecordFacetOptionResponse(string Value, string Label, int Count, bool Retired)
{
    public override string ToString() => nameof(FormRecordFacetOptionResponse);
}

/// <summary>
/// Detalle completo de una respuesta en la forma de la versión con que se cargó (E15, decisión 266 y precisiones 5 y 10).
/// <see cref="ConversationId"/> y <see cref="ConversationInbox"/> (<c>customers</c> o <c>internal</c>) vienen solo si quien consulta
/// tiene permiso sobre esa bandeja.
/// </summary>
public sealed record FormRecordDetailResponse(
    Guid Id,
    string DisplayNumber,
    int VersionNumber,
    DateTime SubmittedAtUtc,
    string Channel,
    FormRecordRespondentResponse Respondent,
    IReadOnlyList<FormRecordCompanyResponse> Companies,
    string FormName,
    IReadOnlyList<FormRecordVersionQuestionResponse> Questions,
    IReadOnlyList<FormSectionTitleResponse> Titles,
    IReadOnlyDictionary<Guid, FormRecordValueResponse?> Values,
    FormRecordSentByResponse? SentBy,
    Guid? ConversationId,
    string? ConversationInbox)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormRecordEnteredByResponse? EnteredBy { get; init; }

    /// <summary>El documento de origen, visible según el acceso vigente a su bandeja.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormRecordSourceDocumentResponse? SourceDocument { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? LocationRequested { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? LocationReceived { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? LocationSkipped { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormRecordState? State { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Corrected { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormWorkflowActorResponse? CorrectedBy { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? SupersededBy { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? PreviousRevisionId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormPreviousApprovalResponse? PreviousApproval { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool PreviousHasPdf { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CorrectionReason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormRecordVoidedResponse? Voided { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanCorrect { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanVoid { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasPdf { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? Version { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormOwnRejectionResponse? Rejection { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormRecordAssistantOriginResponse? Origin { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormRecordChainItemResponse>? Chain { get; init; }

    public override string ToString() => nameof(FormRecordDetailResponse);
}

public sealed record FormPreviousApprovalResponse(string? Name, DateTime AtUtc);

/// <summary>Una pregunta de la versión sellada con que se cargó la respuesta, para su lectura como formulario (E15, 266).</summary>
public sealed record FormRecordVersionQuestionResponse(
    Guid FieldId,
    FormQuestionType Type,
    string Label,
    int? MaxLength,
    int? Decimals,
    IReadOnlyList<FormRecordCatalogFieldResponse>? CatalogFields)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormCalculationInput? Calculation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? RowsOf { get; init; }

    public override string ToString() => nameof(FormRecordVersionQuestionResponse);
}

/// <summary>Quién envió el formulario en la conversación de origen y cuándo (E15, 267).</summary>
public sealed record FormRecordSentByResponse(string? Name, DateTime AtUtc)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ByAssistant { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantName { get; init; }

    public override string ToString() => nameof(FormRecordSentByResponse);
}

public sealed record FormRecordAssistantOriginResponse(IReadOnlyList<FormRecordProposedValueResponse> Proposed);

public sealed record FormRecordProposedValueResponse(Guid FieldId, FormRecordValueResponse? Value, bool Corrected)
{
    public override string ToString() => nameof(FormRecordProposedValueResponse);
}

public enum FormRecordChainRelation { Previous, Next }

public sealed record FormRecordChainItemResponse(Guid RecordId, Guid DefinitionId, string DisplayNumber, string FormName,
    FormRecordChainRelation Relation);

/// <summary>Quién cargó la respuesta en la app y cuándo.</summary>
public sealed record FormRecordEnteredByResponse(string? Name, DateTime AtUtc)
{
    public override string ToString() => nameof(FormRecordEnteredByResponse);
}

/// <summary>Vecinos anterior y siguiente y posición de una respuesta bajo los filtros y el orden activos (E15, precisión 4).</summary>
public sealed record FormRecordNavigationResponse(Guid? PreviousId, Guid? NextId, int Position, int Total);

/// <summary>Tablero de respuestas calculado en la zona horaria de quien consulta (E15, 57 y precisión 9).</summary>
public sealed record FormDashboardResponse(
    FormDashboardPeriod Period,
    int Total,
    IReadOnlyList<FormDashboardCountBucketResponse> Buckets,
    IReadOnlyList<FormDashboardNumberCardResponse> Numbers,
    IReadOnlyList<FormDashboardChoiceCardResponse> Choices,
    IReadOnlyList<FormDashboardBreakdownRowResponse> Respondents,
    FormDashboardBreakdownRowResponse? RespondentsOthers)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormDashboardStateResponse>? States { get; init; }

    public override string ToString() => nameof(FormDashboardResponse);
}

public sealed record FormDashboardStateResponse(FormRecordState State, int Count);

/// <summary>Un período del gráfico de recepción con la fecha civil de inicio (<c>yyyy-MM-dd</c>) y la cantidad recibida.</summary>
public sealed record FormDashboardCountBucketResponse(DateOnly Start, int Count);

/// <summary>Un período del gráfico de una pregunta numérica con el total como texto decimal canónico.</summary>
public sealed record FormDashboardTotalBucketResponse(DateOnly Start, string Total);

/// <summary> Resumen y serie por período de una pregunta numérica de la versión activa (E15, 263).</summary>
public sealed record FormDashboardNumberCardResponse(
    Guid FieldId,
    string Label,
    int Decimals,
    string Sum,
    string? Average,
    string? Min,
    string? Max,
    IReadOnlyList<FormDashboardTotalBucketResponse> Buckets)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Currency { get; init; }

    public override string ToString() => nameof(FormDashboardNumberCardResponse);
}

/// <summary>Reparto de opciones de una pregunta de elegir o de sí/no en el tablero (E15).</summary>
public sealed record FormDashboardChoiceCardResponse(
    Guid FieldId,
    string Label,
    FormQuestionType Type,
    string? CatalogName,
    int Answered,
    IReadOnlyList<FormDashboardBreakdownRowResponse> Options,
    FormDashboardBreakdownRowResponse? Others)
{
    public override string ToString() => nameof(FormDashboardChoiceCardResponse);
}

/// <summary>
/// Una fila de opción, «Otras» o persona en el tablero: <see cref="Share"/> y <see cref="SumShares"/> viajan como fracción redondeada
/// a dos decimales (<c>AwayFromZero</c>), o <c>null</c> sin base, y <see cref="Sums"/> como texto decimal canónico (E15).
/// <see cref="Kind"/> dice, solo en una fila de persona, si cargó una cuenta o un cliente, para que el front nombre como en la
/// planilla a quien llega sin nombre; en una opción y en «Otras» va en <c>null</c>.
/// </summary>
public sealed record FormDashboardBreakdownRowResponse(
    string Label,
    int Count,
    decimal? Share,
    IReadOnlyDictionary<Guid, string> Sums,
    IReadOnlyDictionary<Guid, decimal?> SumShares,
    FormRespondentKind? Kind = null)
{
    public override string ToString() => nameof(FormDashboardBreakdownRowResponse);
}

/// <summary>Ajustes personales del tablero de respuestas guardados por persona y formulario (E15).</summary>
public sealed record FormDashboardSettingsResponse(
    IReadOnlyList<string> HiddenCards,
    IReadOnlyDictionary<string, string> CountBy)
{
    public override string ToString() => nameof(FormDashboardSettingsResponse);
}

public sealed record FormRecordSourceDocumentResponse(Guid Id, string FileName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReviewedBy = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? AutoLoadedAtUtc { get; init; }

    public override string ToString() => nameof(FormRecordSourceDocumentResponse);
}

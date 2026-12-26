using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Qué elemento del formulario ocupa cada posición de <c>Form.children</c>, para mapear punteros de error de Meta (§14).</summary>
public enum WhatsAppFlowChildKind
{
    Question,
    Title,
    Footer,
}

public sealed record WhatsAppFlowChildTarget(WhatsAppFlowChildKind Kind, int Index, Guid? FieldId, Guid? TitleId, int ScreenIndex = 0);

/// <summary>Mapa sellado por pregunta en <c>WhatsAppFlowBindings.FieldMap</c> para decodificar respuestas en E14 B9 (§3 y §14).</summary>
public sealed record WhatsAppFlowFieldEntry(
    string Key,
    Guid FieldId,
    StructuredQuestionType Type,
    bool Required,
    int? MaxLength,
    int? Decimals,
    int? MinSelections,
    int? MaxSelections,
    Guid? CatalogId,
    IReadOnlyDictionary<string, string>? Options,
    bool HasCustomHelp = false,
    string? Label = null,
    int? MinFiles = null,
    int? MaxFiles = null,
    IReadOnlyList<StructuredFormCondition>? VisibleIf = null);

/// <summary>Mapa sellado completo de un Flow publicado.</summary>
public sealed record WhatsAppFlowFieldMap(string Profile, IReadOnlyList<WhatsAppFlowFieldEntry> Fields, int? MaxFileBytes = null,
    WhatsAppFlowRowsMap? Rows = null, IReadOnlyList<WhatsAppFlowChildTarget>? ChildTargets = null)
{
    public IReadOnlyDictionary<string, IReadOnlyList<Guid>>? PrefillScreens { get; init; }
    public bool? HasLogic { get; init; }
    public Guid? RetainedDocumentFieldId { get; init; }
}

/// <summary>El bloque y los límites que quedaron disponibles en el Flow de una versión.</summary>
public sealed record WhatsAppFlowRowsMap(Guid FieldId, int MinRows, int MaxRows);

/// <summary>Metadatos de un adjunto del Flow, antes de descargarlo y verificar su contenido.</summary>
public sealed record WhatsAppFlowFileReference(Guid FieldId, string? FieldLabel, int Position, StructuredQuestionType Type,
    string MediaId, string FileName, string MediaType, string Sha256)
{
    public override string ToString() => nameof(WhatsAppFlowFileReference);
}

/// <summary>Flow JSON estático armado para una versión sellada junto con su hash SHA-256, su mapa de campos y sus punteros (§14).</summary>
public sealed record WhatsAppBuiltFlow(
    string Profile,
    string FlowJson,
    byte[] FlowJsonUtf8,
    string FlowJsonHash,
    string FieldMapJson,
    IReadOnlyList<WhatsAppFlowChildTarget> ChildTargets)
{
    public override string ToString() => nameof(WhatsAppBuiltFlow);
}

/// <summary>Opción dinámica en tiempo de envío o vista previa (<c>{id, title, description?}</c>, §6b y §14).</summary>
public sealed record WhatsAppFlowRuntimeOption(string Id, string Title, string? Description = null, Guid? ItemId = null)
{
    public override string ToString() => nameof(WhatsAppFlowRuntimeOption);
}

/// <summary>Estado de una llamada HTTP hacia la Graph API de Flows (§14): definitivo, incierto o exitoso.</summary>
public enum WhatsAppFlowHttpOutcome
{
    Success,
    Uncertain,
    ValidationFailed,
    DefinitiveFailure,
}

public sealed record WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome Outcome, string? ErrorCode = null);

public sealed record WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome Outcome, string? MetaFlowId = null, string? ErrorCode = null);

public sealed record WhatsAppFlowUploadResult(
    WhatsAppFlowHttpOutcome Outcome,
    IReadOnlyList<string> ValidationPointers,
    string? ErrorCode = null);

public sealed record WhatsAppFlowPublishResult(
    WhatsAppFlowHttpOutcome Outcome,
    IReadOnlyList<string> ValidationPointers,
    string? ErrorCode = null);

public enum WhatsAppFlowRemoteStatus
{
    Published,
    Draft,
    Pending,
    Mismatch,
}

public sealed record WhatsAppFlowVerifyResult(
    WhatsAppFlowHttpOutcome Outcome,
    WhatsAppFlowRemoteStatus? RemoteStatus = null,
    string? AssetSha256 = null,
    IReadOnlyList<string>? ValidationPointers = null,
    string? ErrorCode = null);

/// <summary>
/// Lo que dice Meta del Flow de un binding al consultarlo por id, nombre técnico y WABA (E17, B10): antes de repetir una deprecación sin
/// confirmar y después de cualquier 4xx al deprecar.
/// </summary>
public enum WhatsAppFlowDeprecationCheck
{
    /// <summary>Es ese Flow y sigue publicado, también si Meta le limita o le frena los envíos: se puede pedir el retiro.</summary>
    Published,

    Deprecated,

    /// <summary>Es ese Flow y nunca llegó a publicarse.</summary>
    Draft,

    /// <summary>El Flow no está: la consulta no lo encontró y el listado completo de su cuenta, con el mismo token, tampoco.</summary>
    Missing,

    /// <summary>Otro Flow: su id, su nombre técnico o su cuenta son distintos de los del binding.</summary>
    Mismatch,

    /// <summary>El token no puede ver el Flow o su cuenta.</summary>
    NoAccess,

    /// <summary>
    /// No se sabe: un corte, un 5xx, un 429, un cuerpo ilegible o sin los datos que lo identifican, un estado desconocido o un Flow que la
    /// consulta no encuentra y el listado de su cuenta no descarta.
    /// </summary>
    Uncertain,
}

public sealed record WhatsAppFlowPreviewResult(
    WhatsAppFlowHttpOutcome Outcome,
    string? PreviewUrl = null,
    DateTime? ExpiresAtUtc = null,
    string? ErrorCode = null)
{
    public override string ToString() => nameof(WhatsAppFlowPreviewResult);
}

public sealed record WhatsAppFlowBindingRow(
    Guid Id,
    Guid PublicationId,
    Guid VersionId,
    string WabaId,
    string? MetaFlowId,
    string FlowName,
    WhatsAppFlowPublicationStep Step,
    WhatsAppFlowBindingState State,
    string Profile,
    string FlowJsonHash,
    string FieldMap,
    string? ErrorCode);

public sealed record WhatsAppFlowStepCompletion(
    WhatsAppFlowPublicationStep Step,
    WhatsAppFlowBindingState NextState,
    WhatsAppFlowPublicationStep? NextStep = null,
    string? MetaFlowId = null,
    string? ErrorCode = null);

/// <summary>Estado bajo bloqueo. Si el vínculo ya era terminal, el paso tardío no aporta errores ni indicaciones de revisión.</summary>
public sealed record WhatsAppFlowStepResult(WhatsAppFlowBindingState State, string? ErrorCode, bool Applied);

/// <summary>
/// Un vínculo con un Flow que pudo quedar publicado y todavía no se retiró (E17, B9). Sin <see cref="State"/> falta preguntarle a Forms si
/// su versión se sigue usando; con uno, <see cref="NextCheckAtUtc"/> dice cuándo le toca.
/// </summary>
public sealed record WhatsAppFlowRetirementCheckRow(Guid BindingId, Guid VersionId, WhatsAppFlowDeprecationState? State, DateTime? NextCheckAtUtc);

/// <summary>
/// Un vínculo con un Flow publicado y en qué va su deprecación (E17, B12): <see cref="DeprecationState"/> es <c>null</c> mientras no
/// se marcó retirado, y <see cref="DeprecatedAtUtc"/> dice cuándo se confirmó en Meta.
/// </summary>
public sealed record WhatsAppFlowRetirementRow(Guid BindingId, Guid VersionId, WhatsAppFlowDeprecationState? DeprecationState,
    DateTime? DeprecatedAtUtc);

/// <summary>
/// Un turno de deprecación reservado (E17, B9): el binding, su identidad en Meta (id, nombre técnico y WABA) y el número de turno con
/// que se guarda el resultado. <see cref="CheckFirst"/> pide consultar antes de repetir un intento que quedó sin confirmar.
/// <see cref="ConfirmedPublished"/> es falso para el Flow de una publicación que falló o se descartó (225) sin saber si salió: si sigue
/// en borrador en Meta, no hay nada que retirar. El token no entra: se lee del número de esa WABA justo antes de llamar a Meta.
/// </summary>
public sealed record WhatsAppFlowDeprecationWork(
    Guid BindingId,
    Guid VersionId,
    string WabaId,
    string MetaFlowId,
    string FlowName,
    long Fence,
    bool CheckFirst,
    bool ConfirmedPublished = true)
{
    public override string ToString() => nameof(WhatsAppFlowDeprecationWork);
}

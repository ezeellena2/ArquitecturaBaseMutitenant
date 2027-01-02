using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public enum WhatsAppConversationFilter { Untaken, Mine, All, NeedsPerson }

/// <summary>
/// Un equipo: a quiénes les llegan los chats de una bandeja y cuándo se avisa por correo (null: no avisa). La vista previa
/// trae hasta tres nombres de integrantes.
/// </summary>
public sealed record WhatsAppTeamResponse(Guid Id, string Name, WhatsAppInbox Inbox, int MemberCount, IReadOnlyList<string> MemberPreview,
    int? NotifyAfterMinutes, uint Version)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AssistantId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantName { get; init; }
}

/// <summary>
/// El equipo con todos sus integrantes, sin paginar (hasta 200): el PUT reemplaza la lista entera. En la organización cada
/// integrante es un miembro (memberId); en Plataforma, un operador (accountId).
/// </summary>
public sealed record WhatsAppTeamDetailResponse(Guid Id, string Name, WhatsAppInbox Inbox, IReadOnlyList<WhatsAppReferenceResponse> Members,
    int? NotifyAfterMinutes, uint Version)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AssistantId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantName { get; init; }
}

public sealed record WhatsAppTeamListRequest : PagedRequest
{
    /// <summary>Los ids de las columnas con un dato (264); los integrantes son varios por equipo y ordenan por su cantidad.</summary>
    public static readonly IReadOnlyCollection<string> SortableFields = ["name", "inbox", "memberCount", "notice"];
}

/// <summary>Las personas que se pueden sumar a un equipo: en la organización, miembros activos (memberId); en Plataforma, operadores (accountId).</summary>
public sealed record WhatsAppTeamMemberOptionListRequest : PagedRequest;

public sealed record CreateWhatsAppTeamRequest(string? Name, WhatsAppInbox? Inbox, IReadOnlyList<Guid>? MemberIds, int? NotifyAfterMinutes);

public sealed record UpdateWhatsAppTeamRequest(string? Name, IReadOnlyList<Guid>? MemberIds, int? NotifyAfterMinutes, uint? Version);

public sealed record DeleteWhatsAppTeamRequest(uint? Version);

/// <summary>
/// Una fila de la bandeja. displayNumber es el teléfono de la otra parte en E.164 (el front lo formatea); channel es el número
/// que la recibió, con su estado; la ventana de 24 h se mide desde el último mensaje de la otra parte. assignedToMe lo
/// calcula el back con la sesión.
/// </summary>
public sealed record WhatsAppConversationRowResponse(Guid Id, WhatsAppInbox? Inbox, Guid? ContactId, string? ContactName, string DisplayNumber,
    IReadOnlyList<string> Tags, string? LastMessagePreview, DateTime LastMessageAtUtc, bool Unread, WhatsAppReferenceResponse? Team,
    WhatsAppReferenceResponse? Assignee, bool LinkedToAccount, DateTime? WindowOpenUntilUtc, bool ReadOnly, Guid? AccountId, uint Version,
    WhatsAppConversationChannelResponse Channel, bool AssignedToMe)
{
    /// <summary>El resumen del último mensaje de formulario en la fila de la bandeja (E14, K1), con <see cref="LastMessagePreview"/> en <c>null</c>.</summary>
    public WhatsAppConversationLastFormResponse? LastForm { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppAttentionMode? AttentionMode { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Pinned { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppNeedsPersonResponse? NeedsPerson { get; init; }
}

public sealed record WhatsAppNeedsPersonResponse(DateTime AtUtc, string Reason)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Limit { get; init; }
}

/// <summary>El número que recibió la conversación y su estado (Connected, PaymentMissing o Disconnected); displayNumber en E.164.</summary>
public sealed record WhatsAppConversationChannelResponse(Guid Id, string DisplayNumber, WhatsAppNumberStatus Status);

/// <summary>
/// Cuentan la bandeja entera y no dependen de search, state ni teamId (conversations.totalCount es solo para paginar).
/// Organización: customers e internal son el total de cada bandeja, con 0 en la que la persona no puede ver; untaken es de la
/// bandeja de la ruta. Plataforma: customers son todas las consultas, internal es 0 y untaken, las consultas sin tomar.
/// </summary>
public sealed record WhatsAppConversationCountsResponse(int Customers, int Internal, int Untaken);

public sealed record WhatsAppConversationListResponse(PagedResult<WhatsAppConversationRowResponse> Conversations, WhatsAppConversationCountsResponse Counts);

public sealed record WhatsAppConversationListRequest : PagedRequest
{
    public WhatsAppInbox? Inbox { get; init; }
    public Guid? TeamId { get; init; }
    public WhatsAppConversationFilter? State { get; init; }
}

/// <summary>
/// Un mensaje de la conversación. Las notas nunca salen a Meta. En las bandejas, los archivos se describen
/// por separado del contenido del mensaje. Un
/// mensaje saliente sin author es la respuesta automática del bot, salvo que tenga SentFromPhone.
/// </summary>
public sealed record WhatsAppChatMessageResponse(Guid Id, WhatsAppChatMessageKind Kind, Domain.WhatsApp.WhatsAppMessageDirection Direction,
    string? Author, string? Text, WhatsAppMediaKind? MediaKind, WhatsAppChatMessageStatus Status, string? FailureReason, DateTime CreatedAtUtc)
{
    /// <summary>Quién marcó como revisado un mensaje «Sin confirmar» (ADR 0066, B7); null sin revisión.</summary>
    public string? ReviewedByName { get; init; }

    /// <summary>Cuándo se marcó como revisado; null sin revisión.</summary>
    public DateTime? ReviewedAtUtc { get; init; }

    /// <summary>
    /// true en un mensaje saliente que la organización mandó desde la app WhatsApp Business del celular, en coexistencia
    /// (decisión 2 de los arreglos de la revisión); false en todos los demás.
    /// </summary>
    public bool SentFromPhone { get; init; }

    /// <summary>true si no salió por una falla pasajera de WhatsApp, que no lo recibió: se puede volver a mandar sin duplicarlo (KAN-883).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanRetry { get; init; }

    /// <summary>La tarjeta de un formulario enviado o recibido en la conversación (E14, K1); <c>null</c> en los demás mensajes.</summary>
    public WhatsAppChatMessageFormResponse? Form { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantName { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppFormNoticeResponse? FormNotice { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppChatFileResponse? File { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppChatLocationRequestResponse? LocationRequest { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppChatLocationResponse? Location { get; init; }

    /// <summary>Contacto recibido en el chat de la organización, mientras se conserve su contenido.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppSharedContact? SharedContact { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AssistantActionId { get; init; }

    /// <summary>Distingue el enlace al motivo del documento, sin cargar datos de su lectura.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppDocumentAction? DocumentAction { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Transcript { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? TranscriptionFailed { get; init; }

    public WhatsAppChatMessageResponse WithoutFiles() => this with
    {
        File = null,
        Form = Form?.WithoutFiles(),
        SharedContact = null,
        DocumentAction = null,
    };
}

public enum WhatsAppDocumentAction { Proposed, Asked }

public sealed record WhatsAppFormNoticeResponse(WhatsAppFormNoticeKind Kind, string FormName);

public sealed record WhatsAppChatLocationRequestResponse(string FormName, string State);

public sealed record WhatsAppChatLocationResponse(decimal Latitude, decimal Longitude)
{
    public override string ToString() => nameof(WhatsAppChatLocationResponse);
}

/// <summary>La conversación y sus mensajes: la página 1 trae los más recientes, en orden descendente.</summary>
public sealed record WhatsAppConversationResponse(WhatsAppConversationRowResponse Conversation, PagedResult<WhatsAppChatMessageResponse> Messages)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppAssistantDraftResponse? AssistantDraft { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<WhatsAppFormSuggestionResponse>? Suggestions { get; init; }
}

public sealed record WhatsAppFormSuggestionResponse(Guid Id, Guid DefinitionId, Guid VersionId, string Name)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? VersionNumber { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<WhatsAppFormSuggestionPrefillResponse>? Prefill { get; init; }

    public override string ToString() => nameof(WhatsAppFormSuggestionResponse);
}

public sealed record WhatsAppFormSuggestionPrefillResponse(Guid FieldId, string Label, WhatsAppFormSuggestionValueResponse Value)
{
    public override string ToString() => nameof(WhatsAppFormSuggestionPrefillResponse);
}

public sealed record WhatsAppFormSuggestionValueResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Text,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Number,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? Date,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Bool,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChoiceLabel)
{
    public override string ToString() => nameof(WhatsAppFormSuggestionValueResponse);
}

public sealed record WhatsAppAssistantDraftResponse(Guid SourceMessageId, string Text)
{
    public override string ToString() => nameof(WhatsAppAssistantDraftResponse);
}

public sealed record WhatsAppConversationMessagesRequest : PagedRequest;

public sealed record SendWhatsAppMessageRequest(string? Text)
{
    public override string ToString() => nameof(SendWhatsAppMessageRequest);
}

public sealed record AddWhatsAppNoteRequest(string? Text)
{
    public override string ToString() => nameof(AddWhatsAppNoteRequest);
}

public sealed record TransferWhatsAppConversationRequest(Guid? TeamId, Guid? MemberId, uint? Version);

public sealed record WhatsAppTemplateOptionResponse(Guid TemplateId, string Name, WhatsAppTemplateCategory Category, string Body,
    IReadOnlyList<string> Variables, Money? EstimatedCost, bool IsApproximate);

/// <summary>Un equipo al que se puede pasar el chat, con la cantidad de personas.</summary>
public sealed record WhatsAppTransferTeamResponse(Guid Id, string Name, int MemberCount);

/// <summary>Una persona del equipo del chat a la que se le puede pasar, con los chats que ya tiene tomados.</summary>
public sealed record WhatsAppTransferPersonResponse(Guid Id, string Name, int TakenCount);

public sealed record WhatsAppTransferOptionListRequest : PagedRequest;

/// <summary>Los sin tomar de cada bandeja que la persona puede ver; null en la que no tiene permiso.</summary>
public sealed record WhatsAppUntakenResponse(int? Customers, int? Internal);

/// <summary>Cuántas consultas en Plataforma esperan ser tomadas.</summary>
public sealed record WhatsAppPlatformUntakenResponse(int Untaken);

public sealed record WhatsAppTemplateOptionListRequest : PagedRequest;

/// <summary>Los equipos de la bandeja de la ruta, para el filtro «Equipo».</summary>
public sealed record WhatsAppInboxTeamListRequest : PagedRequest;

public sealed record SendWhatsAppTemplateRequest(Guid? TemplateId, IReadOnlyList<string>? Variables)
{
    public override string ToString() => nameof(SendWhatsAppTemplateRequest);
}

/// <summary>El último formulario enviado o recibido en la fila de la bandeja (E14, K1 y decisión 240).</summary>
public sealed record WhatsAppConversationLastFormResponse(string? FormName, WhatsAppConversationLastFormState State)
{
    public override string ToString() => nameof(WhatsAppConversationLastFormResponse);
}

/// <summary>
/// La tarjeta de un formulario en el hilo del chat (E14, K1): al salir (<c>Waiting</c>, <c>Answered</c> o <c>Unanswered</c>) y al
/// llegar (<c>Saving</c>, <c>Receiving</c>, <c>Saved</c>, <c>Rejected</c>, <c>Late</c> o <c>Unrecognized</c>). Sin <c>formrecords.read</c>,
/// <see cref="CanReadValues"/> es <c>false</c> y <see cref="Values"/> va en <c>null</c>.
/// </summary>
public sealed record WhatsAppChatMessageFormResponse(Guid? SessionId, string? FormName, int? VersionNumber,
    WhatsAppMessageFormState State, string? ErrorCode, string? ErrorFieldLabel, string? DisplayNumber,
    IReadOnlyList<WhatsAppFormValueResponse>? Values, bool CanReadValues)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppFormRecordAfterResponse? After { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? FormId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? RecordId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<StructuredRecordFileResponse>? Files { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FileCount { get; init; }

    /// <summary>Solo en las bandejas, <c>true</c> durante <c>Receiving</c> si la descarga espera un reintento programado. En los demás estados se omite.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Retrying { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WhatsAppFormDocumentPrefillResponse? DocumentPrefill { get; init; }

    public WhatsAppChatMessageFormResponse WithoutFiles() => this with
    {
        FormId = null,
        RecordId = null,
        Files = null,
        FileCount = null,
        Retrying = null,
        DocumentPrefill = null,
        Values = Values is null ? null : [.. Values.Where(value => value.Type is not (WhatsAppFormValueType.Photo or WhatsAppFormValueType.Document))],
    };

    public override string ToString() => nameof(WhatsAppChatMessageFormResponse);
}

/// <summary>Resumen sellado de un envío por documento. Omite los valores de las preguntas y el identificador del original.</summary>
public sealed record WhatsAppFormDocumentPrefillResponse(bool OriginalAttached, int FieldCount, IReadOnlyList<string> FieldLabels)
{
    public override string ToString() => nameof(WhatsAppFormDocumentPrefillResponse);
}

/// <summary>
/// Un valor respondido en la tarjeta del chat (E14, §5 y decisión 263): en «Elegir varias», <see cref="Value"/> es la lista de textos
/// en el orden recibido; en una pregunta de catálogo, el código, el detalle sellados y el nombre actual del catálogo van separados.
/// </summary>
public sealed record WhatsAppFormValueResponse(Guid FieldId, string Label, WhatsAppFormValueType Type, JsonElement? Value,
    string? CatalogName, string? Code, string? Detail)
{
    public override string ToString() => nameof(WhatsAppFormValueResponse);
}

/// <summary>
/// Los formularios que se pueden mandar desde la conversación (E14, §5): <see cref="Available"/> en <c>false</c> sin <see cref="Reason"/>
/// esconde el botón (Forms no está disponible), y con <see cref="Reason"/> lo deja apagado con su motivo.
/// </summary>
public sealed record WhatsAppSendableFormsResponse(bool Available, string? Reason, string Culture,
    PagedResult<WhatsAppFormChoiceResponse> Forms)
{
    public override string ToString() => nameof(WhatsAppSendableFormsResponse);
}

/// <summary>Un formulario del selector de envío, con o sin una versión que se pueda mandar.</summary>
[JsonDerivedType(typeof(WhatsAppSendableFormResponse))]
[JsonDerivedType(typeof(WhatsAppAppOnlyFormResponse))]
public abstract record WhatsAppFormChoiceResponse(Guid DefinitionId, string Name, string Prefix);

/// <summary>La fila apagada del selector para un formulario publicado explícitamente solo en la app.</summary>
public sealed record WhatsAppAppOnlyFormResponse(Guid DefinitionId, string Name, string Prefix)
    : WhatsAppFormChoiceResponse(DefinitionId, Name, Prefix)
{
    public bool AppOnly { get; } = true;

    public override string ToString() => nameof(WhatsAppAppOnlyFormResponse);
}

/// <summary>Un formulario publicado disponible para el diálogo «Enviar formulario» (E14, §5).</summary>
public sealed record WhatsAppSendableFormResponse(Guid DefinitionId, Guid VersionId, int VersionNumber, string Name, string Prefix,
    int QuestionCount, IReadOnlyList<WhatsAppFormOptionCountResponse> OptionCounts,
    IReadOnlyList<WhatsAppFormOfferProblemResponse> OfferProblems)
    : WhatsAppFormChoiceResponse(DefinitionId, Name, Prefix)
{
    public override string ToString() => nameof(WhatsAppSendableFormResponse);
}

/// <summary>La cantidad de opciones ofrecidas en una pregunta «De un catálogo», sin exponer los nombres de las opciones (E14, §5 y §16).</summary>
public sealed record WhatsAppFormOptionCountResponse(Guid FieldId, string Label, int Count)
{
    public override string ToString() => nameof(WhatsAppFormOptionCountResponse);
}

/// <summary>
/// Un problema de la oferta de opciones o del canal que impide mandar el formulario en esta conversación (E14, §5):
/// <c>minSelections</c> va con <c>TooFewOptions</c> y <c>maxOptions</c>, el tope de la pregunta, con <c>TooManyOptions</c>;
/// <c>dataName</c>, el dato que le falta a quien lo recibe, con <c>RecipientDataMissing</c> (E16).
/// </summary>
public sealed record WhatsAppFormOfferProblemResponse(Guid? FieldId, string? Label, string Code, int? MinSelections, int? MaxOptions,
    string? DataName = null)
{
    public override string ToString() => nameof(WhatsAppFormOfferProblemResponse);
}

/// <summary>La sesión y el mensaje creados al encolar el envío de un formulario por WhatsApp (E14, §5).</summary>
public sealed record SendWhatsAppFormResponse(Guid SessionId, Guid MessageId)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal Guid? OutboxMessageId { get; init; }
}

/// <summary>Los formularios publicados disponibles para mandar desde la conversación (E14, §5 y B8).</summary>
public sealed record WhatsAppSendableFormListRequest : PagedRequest;

/// <summary>Mandar un formulario desde una conversación; <see cref="Text"/> en <c>null</c> usa el mensaje por defecto en el idioma del destinatario (T10).</summary>
public sealed record SendWhatsAppFormRequest(Guid? DefinitionId, Guid? VersionId, string? Text)
{
    public override string ToString() => nameof(SendWhatsAppFormRequest);
}

/// <summary>Oferta sellada de una pregunta «De un catálogo» guardada cifrada en <c>WhatsAppFlowSession.ProtectedOffer</c> (E14, §3 y T19).</summary>
internal sealed record WhatsAppStoredFieldOffer(Guid FieldId, IReadOnlyList<WhatsAppStoredOfferedOption> Options)
{
    public override string ToString() => nameof(WhatsAppStoredFieldOffer);
}

/// <summary>Una opción dinámica numerada <c>o1..oN</c> dentro de la oferta sellada de la sesión (E14, §3, T18 y T19).</summary>
internal sealed record WhatsAppStoredOfferedOption(
    string LocalId,
    Guid CatalogId,
    Guid ItemId,
    string Text,
    string? Detail = null,
    string? Code = null,
    string? Value = null)
{
    public override string ToString() => nameof(WhatsAppStoredOfferedOption);
}

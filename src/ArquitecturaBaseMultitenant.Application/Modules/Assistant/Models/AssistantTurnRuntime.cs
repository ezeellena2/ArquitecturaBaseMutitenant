using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Vincula el turno admitido con la referencia que evita repetir el mismo pedido.</summary>
public sealed record AssistantTurnAdmission(IdempotentReference Reference, Guid TurnId);
public sealed record AssistantTurnFrame(string Event, int Sequence, JsonElement Data);
public sealed record AssistantTurnRead(IReadOnlyList<AssistantTurnFrame> Frames, bool Terminal);
/// <summary>Lectura decidida por la persona. El modelo solo recibe el resultado, sin herramientas para cambiarla.</summary>
public sealed record AssistantSelectedQuery(string Query, Guid CompanyId, string Label, JsonElement Arguments)
{
    public string Key => Query[..Query.LastIndexOf('@')];
}

public sealed record AssistantTurnExecution(Guid TurnId, Guid LeaseId, IReadOnlyList<ChatMessage> Messages,
    IReadOnlyList<AITool> Tools, AssistantChatBinding Binding, bool RecoverOnly,
    Guid ConversationId = default, IReadOnlyList<AssistantMessageResponse>? ContextMessages = null, DateTime DeadlineAtUtc = default,
    AssistantRequestPlace? Requester = null, IReadOnlyList<string>? OfferedActions = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public AssistantSelectedQuery? PendingChoice { get; init; }
    internal bool NeedsPreparation => !RecoverOnly && PendingChoice is null;
    /// <summary>Declaraciones autorizadas al inicio, que solo se ofrecen tras descubrirlas en el catálogo vigente.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<AITool> DeferredTools { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, ChatMessage[]> ToolContext { get; init; } = new Dictionary<string, ChatMessage[]>();
    internal AssistantToolOffer? Offer { get; init; }

    /// <summary>La precarga de pantalla también se puede retirar antes de reenviar el pedido.</summary>
    public AssistantTurnExecution WithPreload(IReadOnlyList<ChatMessage> added)
    {
        var prepared = this with { Messages = [.. Messages, .. added], PendingScreenContext = null, PendingChoice = null };
        if (added.Count == 0 || PendingScreenContext is not { } context || Offer is null) return prepared;
        return prepared with
        {
            Offer = Offer with { Screen = context.Screen },
            ToolContext = new Dictionary<string, ChatMessage[]>(ToolContext, StringComparer.Ordinal) { [context.Screen] = [.. added] },
        };
    }

    /// <summary>Un reintento reenvía el mismo pedido. Ante una baja, no se puede reenviar el original.</summary>
    public bool RetainsOfferOf(AssistantTurnExecution original) => original.Offer is not { } prior || Offer is { } current
        && prior.Screen == current.Screen
        && prior.Reads.IsSubsetOf(current.Reads) && prior.Topics.IsSubsetOf(current.Topics)
        && prior.Datasets.IsSubsetOf(current.Datasets) && prior.Actions.IsSubsetOf(current.Actions);
    public IReadOnlySet<string>? OfferedAuthoring { get; init; }
    public IReadOnlySet<string>? OfferedHomeHandoff { get; init; }
    public StructuredAuthoringExampleOffer? DocumentAuthoringExample { get; init; }
    /// <summary>Permisos vivos que siguen haciendo falta al enviar el ejemplo o las plantillas al proveedor.</summary>
    public IReadOnlyList<string>? DocumentAuthoringPermissions { get; init; }
    public bool CanContinueAuthoring { get; init; }
    public int StartCallSequence { get; init; } = 1;
    public int MaxOutputTokens { get; init; } = AssistantTechnicalLimits.MaxOutputTokens;
    /// <summary>Contexto de pantalla del último mensaje de la persona, pendiente de precargarse antes de llamar al modelo.</summary>
    public AssistantMessageContextResponse? PendingScreenContext { get; init; }
}
/// <summary>Techo de la oferta del turno. Las herramientas compartidas se acotan por tema y operación, antes de paginar.</summary>
internal sealed record AssistantToolOffer(IReadOnlySet<string> Reads, IReadOnlySet<string> Topics,
    IReadOnlySet<string> Datasets, IReadOnlySet<string> Actions, string? Screen = null)
{
    internal bool Includes(AssistantCapabilityItem item) => item.Kind switch
    {
        "read" => Reads.Contains(item.Key),
        "explain" => Topics.Contains(item.Key),
        "report" => Datasets.Contains($"{item.Key}@{item.Version}"),
        "action" => Actions.Contains($"{item.Key}@{item.Version}"),
        _ => false,
    };
}

/// <summary>La cultura y la zona del perfil de quien pidió el turno, con las que va la hora del pedido (0064 §9).</summary>
public sealed record AssistantRequestPlace(string Culture, string TimeZoneId);
public sealed record AssistantToolExecution(string Data, IReadOnlyList<Guid> SubjectUserIds)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<string> DiscoveredTools { get; init; } = [];
    /// <summary>Lo que devolvió una herramienta de acciones (0068 §7): el turno anota ahí si ya hubo una propuesta aceptada.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public AssistantActionToolData? Action { get; init; }

    /// <summary>El reporte aceptado de <c>report</c> (ADR 0074, pilar 2): el turno lo guarda con su mensaje.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public AssistantReportDraft? Report { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public AssistantAuthoringToolDraft? Authoring { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public StructuredAuthoringDecline? VerifiedDecline { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<Domain.Assistant.AssistantSubjectLabel> SubjectLabels { get; init; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<Guid> SubjectMemberIds { get; init; } = [];

    [System.Text.Json.Serialization.JsonIgnore]
    public AssistantStoredSource? ScreenSource { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string? QueryKey { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<AssistantMessageChoiceResponse>? Choices { get; init; }

    /// <summary>Lo que hay que seguir teniendo para ver lo consultado: se vuelve a mirar en cada guardado de texto y al cerrar.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public AssistantReadRequirement? Requirement { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    internal IReadOnlyList<AssistantReadRequirement> AdditionalRequirements { get; init; } = [];
}
public sealed record AssistantAuthoringToolDraft(Guid Id, StructuredAuthoringDraft Proposal);
public sealed record AssistantChatBinding(AssistantMode Mode, Guid ModelId, string ProviderModelId, AssistantEffort Effort)
{
    /// <summary>La ejecución fija este indicador únicamente para un turno de autoría admitido.</summary>
    public bool OffersAuthoring { get; init; }
}
/// <summary><c>Readable</c>: false si su rol o su estado los escribió una versión más nueva; la conversación no se arma (0064 §6).</summary>
public sealed record AssistantHistoryMessageRow(Guid Id, string Role, bool PrivacySubjectsKnown, Guid[] SubjectUserIds, bool Readable,
    Guid[]? SubjectMemberIds = null);
/// <summary>Sujetos citados en una conversación: cuentas globales y membresías/invitaciones sin cuenta.</summary>
public sealed record AssistantConversationSubjectsRow(Guid[] UserIds, Guid[] MemberIds)
{
    public static AssistantConversationSubjectsRow Empty { get; } = new([], []);
    public bool IsEmpty => UserIds.Length == 0 && MemberIds.Length == 0;
}
/// <summary>
/// De lo citado en una conversación, a quién ya no se puede nombrar. Una baja la esconde o, guardada, la deja de solo lectura. Una
/// invitación que terminó sin aceptarse no le hace nada: solo la exportación deja de nombrar a esa persona.
/// </summary>
public sealed record AssistantConversationPrivacy(IReadOnlySet<Guid> Deleted, IReadOnlySet<Guid> EndedInvitations);
/// <summary>
/// <c>KnownEngine</c>: false si lo selló un motor más nuevo; solo llega vencido, para cerrarlo y devolver el cupo (0064 §6).
/// <c>TraceParent</c>: la traza de quien lo pidió, que continúa el worker (0064 §11).
/// </summary>
public sealed record AssistantTurnDiscovery(Guid TurnId, ExecutionActor Actor, bool KnownEngine, string? TraceParent = null, Guid? LeaseId = null);
public sealed record AssistantTitleCall(AssistantChatBinding Binding, uint ConversationVersion, int Sequence,
    IReadOnlyList<ChatMessage> Messages);

/// <summary>Storage-only envelopes, never returned as SSE payloads.</summary>
public static class AssistantTurnJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(), new AssistantTurnMoneyConverter() },
    };
    public static AssistantTurnFrame Frame(string kind, int sequence, object data) =>
        new(kind, sequence, JsonSerializer.SerializeToElement(data, data.GetType(), Options));
    public static string Serialize<T>(T data) => JsonSerializer.Serialize(data, Options);
    public static T Restore<T>(string data) => JsonSerializer.Deserialize<T>(data, Options)
        ?? throw new InvalidOperationException("A durable turn snapshot is missing.");
}

/// <summary>Private storage and SSE JsonElement use the same amount/ISO shape as the frozen wire contract.</summary>
internal sealed class AssistantTurnMoneyConverter : System.Text.Json.Serialization.JsonConverter<Domain.ValueObjects.Money>
{
    public override Domain.ValueObjects.Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var value = document.RootElement;
        var currency = Domain.ValueObjects.CurrencyCode.Create(value.GetProperty("currency").GetString());
        if (currency.IsFailure) throw new JsonException("The stored currency is invalid.");
        return new Domain.ValueObjects.Money(value.GetProperty("amount").GetDecimal(), currency.Value);
    }
    public override void Write(Utf8JsonWriter writer, Domain.ValueObjects.Money value, JsonSerializerOptions options)
    {
        writer.WriteStartObject(); writer.WriteNumber("amount", value.Amount);
        writer.WriteString("currency", value.Currency.Value); writer.WriteEndObject();
    }
}

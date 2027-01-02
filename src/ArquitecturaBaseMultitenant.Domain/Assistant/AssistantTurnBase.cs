using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public abstract class AssistantTurnBase : Entity, IAssistantTurn
{
    public Guid ConversationId { get; private set; }
    public Guid? LeaseId { get; private set; }
    public AssistantTurnStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? LeaseExpiresAtUtc { get; private set; }

    public Guid UserMessageId { get; private set; }
    public Guid AssistantMessageId { get; private set; }
    public Guid BindingId { get; private set; }
    public Guid[] ContextMessageIds { get; private set; } = [];
    public void CaptureContext(IReadOnlyCollection<Guid> ids) => ContextMessageIds = ids.Distinct().ToArray();
    /// <summary>
    /// Las acciones que ofreció el turno, selladas (0068 §6): un arreglo JSON de ids con versión, como <c>users.invite@1</c>.
    /// Solo se proponen esas, y cada llamada vuelve a autorizar. Nulo si el turno no ofreció ninguna.
    /// </summary>
    public string? OfferedActions { get; private set; }
    public const int OfferedActionKeyLength = 80;

    /// <summary>Sella las acciones del turno una sola vez, al aceptarlo; una lista vacía no sella nada.</summary>
    public void OfferActions(IReadOnlyCollection<string> keys)
    {
        if (OfferedActions is not null) throw new InvalidOperationException("The offered actions are sealed once.");
        if (keys.Any(key => string.IsNullOrWhiteSpace(key) || key.Length > OfferedActionKeyLength))
            throw new ArgumentException("An offered action is an id with its version.", nameof(keys));
        if (keys.Count > 0) OfferedActions = System.Text.Json.JsonSerializer.Serialize(keys.Distinct(StringComparer.Ordinal).ToArray());
    }

    /// <summary>Los ids con versión que selló el turno; vacío si no ofreció ninguna.</summary>
    public IReadOnlyList<string> ReadOfferedActions() => OfferedActions is null ? []
        : System.Text.Json.JsonSerializer.Deserialize<string[]>(OfferedActions) ?? [];

    public string EventsJson { get; private set; } = "[]";
    public int Sequence { get; private set; }
    public uint? AdmissionVersion { get; private set; }
    public void CaptureAdmissionVersion(uint version) => AdmissionVersion ??= version;
    public void Bind(Guid userMessageId, Guid assistantMessageId, Guid bindingId)
    {
        UserMessageId = userMessageId; AssistantMessageId = assistantMessageId; BindingId = bindingId;
    }
    public void Checkpoint(string eventsJson, int sequence) { EventsJson = eventsJson; Sequence = sequence; }
    public void Finish(string status)
    {
        var state = Enum.Parse<AssistantTurnStatus>(status);
        if (!Enum.IsDefined(state)) throw new ArgumentException("A defined status is required.", nameof(status));
        Status = state;
    }
    protected void Initialize(Guid conversationId, DateTime nowUtc)
    {
        if (conversationId == Guid.Empty) throw new ArgumentException("A conversation is required.", nameof(conversationId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        ConversationId = conversationId; Status = AssistantTurnStatus.Pending; CreatedAtUtc = nowUtc;
    }
}

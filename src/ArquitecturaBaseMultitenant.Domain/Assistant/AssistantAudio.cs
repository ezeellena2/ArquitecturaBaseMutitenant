using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public enum AssistantAudioState { Pending, Ready, Failed }

/// <summary>Vínculo de la grabación privada con el pedido que la originó y, después, con su conversación.</summary>
public sealed class AssistantAudio : Entity, ITenantOwned
{
    public const string FileUse = "assistant:audio";

    private AssistantAudio() { }
    private AssistantAudio(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public Guid FileId { get; private set; }
    public Guid? ConversationId { get; private set; }
    public AssistantAudioState State { get; private set; }
    public string? Transcript { get; private set; }
    public string ProviderModelId { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime DeadlineAtUtc { get; private set; }
    public DateTime? CallStartedAtUtc { get; private set; }

    public static AssistantAudio Create(Guid operationId, Guid requestId, Guid owner, Guid fileId, string providerModelId, DateTime nowUtc, DateTime deadlineAtUtc)
    {
        if (operationId == Guid.Empty || requestId == Guid.Empty || owner == Guid.Empty || fileId == Guid.Empty)
            throw new ArgumentException("Audio requires a request, an owner and a registered file.");
        if (nowUtc.Kind != DateTimeKind.Utc || deadlineAtUtc.Kind != DateTimeKind.Utc || deadlineAtUtc <= nowUtc)
            throw new ArgumentException("Audio requires a valid UTC deadline.");
        ArgumentException.ThrowIfNullOrWhiteSpace(providerModelId);
        return new(operationId)
        {
            RequestId = requestId,
            OwnerUserId = owner,
            FileId = fileId,
            ProviderModelId = providerModelId,
            State = AssistantAudioState.Pending,
            CreatedAtUtc = nowUtc,
            DeadlineAtUtc = deadlineAtUtc,
        };
    }

    public void Begin(DateTime nowUtc)
    {
        if (State != AssistantAudioState.Pending || CallStartedAtUtc is not null || nowUtc >= DeadlineAtUtc)
            throw new InvalidOperationException("The audio transcription cannot be called again.");
        CallStartedAtUtc = nowUtc;
    }

    public void Finish(string? transcript)
    {
        if (State != AssistantAudioState.Pending) return;
        Transcript = string.IsNullOrWhiteSpace(transcript) ? null : transcript;
        State = Transcript is null ? AssistantAudioState.Failed : AssistantAudioState.Ready;
    }

    public void Bind(Guid conversationId)
    {
        if (State != AssistantAudioState.Ready || conversationId == Guid.Empty
            || ConversationId is { } previous && previous != conversationId)
            throw new InvalidOperationException("Only ready audio of this conversation can be named.");
        ConversationId = conversationId;
    }
}

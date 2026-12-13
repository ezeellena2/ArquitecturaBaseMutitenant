namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record SendAssistantMessageRequest(string? Text, IReadOnlyList<Guid>? AttachmentIds, uint? ConversationVersion)
{
    public Guid? AudioRequestId { get; init; }
    public AssistantAuthoringKind? AuthoringKind { get; init; }

    public override string ToString() => "SendAssistantMessageRequest { [REDACTED] }";
}

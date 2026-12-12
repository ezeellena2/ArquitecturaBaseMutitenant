
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;

public sealed record SendAssistantMessageHttpRequest(string? Text, IReadOnlyList<Guid>? AttachmentIds, uint? ConversationVersion)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? AudioRequestId { get; init; }

    public override string ToString() => "SendAssistantMessageHttpRequest { [REDACTED] }";
}

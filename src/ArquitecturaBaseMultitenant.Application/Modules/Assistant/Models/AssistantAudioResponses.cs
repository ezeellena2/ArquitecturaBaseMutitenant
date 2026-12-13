using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record AssistantAudioAcceptedResponse(AssistantAudioState State);

public sealed record AssistantAudioStatusResponse(AssistantAudioState State)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Transcript { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Error { get; init; }

    public override string ToString() => nameof(AssistantAudioStatusResponse);
}

public sealed record AssistantMessageAudioResponse(Guid RequestId, string Transcript)
{
    public override string ToString() => nameof(AssistantMessageAudioResponse);
}
